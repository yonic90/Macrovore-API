using System.Text.Json;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using NutritionApi.Data;
using NutritionApi.Data.Entities;
using NutritionApi.Services;

namespace NutritionApi.Jobs;

/// <summary>Hangfire jobs for the ai-jobs queue. LLM/vision behind interfaces (mock in dev).</summary>
public class AiJobRunner
{
    private readonly AppDbContext _db;
    private readonly IVisionOcrService _vision;
    private readonly ILlmService _llm;
    private readonly ILogger<AiJobRunner> _logger;

    public AiJobRunner(AppDbContext db, IVisionOcrService vision, ILlmService llm, ILogger<AiJobRunner> logger)
    { _db = db; _vision = vision; _llm = llm; _logger = logger; }

    [Queue(JobQueues.AiJobs)]
    [AutomaticRetry(Attempts = 3, OnAttemptsExceeded = AttemptsExceededAction.Delete)]
    public async Task ProcessLabelOcrAsync(Guid jobId, CancellationToken ct = default)
    {
        var job = await _db.AiJobs.FirstAsync(j => j.Id == jobId, ct);
        job.Status = AiJobStatus.Processing;
        await _db.SaveChangesAsync(ct);
        try
        {
            var input = JsonSerializer.Deserialize<Dictionary<string, string>>(job.Input ?? "{}")!;
            var ocr = await _vision.ExtractLabelAsync(input["s3Key"], ct);
            job.Result = JsonSerializer.Serialize(ocr);
            job.Status = AiJobStatus.Done;
            // attach OCR result to the photo row
            if (input.TryGetValue("photoId", out var pid) && Guid.TryParse(pid, out var photoId))
            {
                var photo = await _db.ProductPhotos.FirstOrDefaultAsync(p => p.Id == photoId, ct);
                if (photo != null)
                {
                    photo.OcrStatus = OcrStatus.Done;
                    photo.OcrResult = job.Result;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Label OCR failed for job {JobId}", jobId);
            job.Status = AiJobStatus.Failed;
            job.Result = JsonSerializer.Serialize(new { error = ex.Message });
        }
        job.CompletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
    }

    [Queue(JobQueues.AiJobs)]
    [AutomaticRetry(Attempts = 3, OnAttemptsExceeded = AttemptsExceededAction.Delete)]
    public async Task ProcessTextParseAsync(Guid jobId, CancellationToken ct = default)
    {
        var job = await _db.AiJobs.FirstAsync(j => j.Id == jobId, ct);
        job.Status = AiJobStatus.Processing;
        await _db.SaveChangesAsync(ct);
        try
        {
            var input = JsonSerializer.Deserialize<Dictionary<string, string>>(job.Input ?? "{}")!;
            var text = input.TryGetValue("text", out var t) ? t : input.GetValueOrDefault("transcript") ?? "";
            var items = await _llm.ParseAsync(text, job.UserId, ct);
            job.Result = JsonSerializer.Serialize(new { items });
            job.Status = AiJobStatus.Done;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Text parse failed for job {JobId}", jobId);
            job.Status = AiJobStatus.Failed;
            job.Result = JsonSerializer.Serialize(new { error = ex.Message });
        }
        job.CompletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
    }
}
