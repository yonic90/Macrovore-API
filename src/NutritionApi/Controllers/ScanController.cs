using Hangfire;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NutritionApi.Auth;
using NutritionApi.Configuration;
using NutritionApi.Data;
using NutritionApi.Data.Entities;
using NutritionApi.Dtos;
using NutritionApi.Jobs;
using NutritionApi.Services;

namespace NutritionApi.Controllers;

[Route("v1")]
public class ScanController : BaseApiController
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _cu;
    private readonly IFoodLookupService _lookup;
    private readonly IS3StorageService _s3;
    private readonly S3Options _s3opt;
    private readonly IBackgroundJobClient _jobs;

    public ScanController(AppDbContext db, ICurrentUser cu, IFoodLookupService lookup, IS3StorageService s3,
        IOptions<AppOptions> options, IBackgroundJobClient jobs)
    { _db = db; _cu = cu; _lookup = lookup; _s3 = s3; _s3opt = options.Value.S3; _jobs = jobs; }

    private Guid Uid => UserIdOrThrow(_cu);

    /// <summary>Scan a barcode: runs the lookup chain (local -> OFF -> FDC). 404 if unknown.</summary>
    [HttpPost("scan/barcode")]
    public async Task<IActionResult> ScanBarcode([FromBody] ScanBarcodeRequest req)
    {
        var found = await _lookup.FindByBarcodeAsync(req.Code, Uid, HttpContext.RequestAborted);
        if (found == null) return NotFound(new { error = "Unknown barcode - create the product", barcode = req.Code });
        return Ok(ProductDto.From(found.Product, found.MatchedFrom));
    }

    /// <summary>Presigned upload for a label photo -> enqueues AiJob type=Label (vision OCR).</summary>
    [HttpPost("scan/label")]
    public async Task<ActionResult<object>> ScanLabel([FromBody] LabelScanRequest req)
    {
        if (req.SizeBytes > _s3opt.MaxUploadBytes) return BadRequest(new { error = "File too large" });
        if (!_s3opt.AllowedContentTypes.Contains(req.ContentType)) return BadRequest(new { error = "Content-Type not allowed" });
        var key = $"users/{Uid}/scans/{Guid.NewGuid()}.jpg";
        var presigned = await _s3.CreatePresignedPutAsync(key, req.ContentType, _s3opt.MaxUploadBytes, TimeSpan.FromMinutes(_s3opt.PresignPutMinutes));
        var photo = new ProductPhoto { ProductId = null, UserId = Uid, S3Key = key, OcrStatus = OcrStatus.Pending };
        var job = new AiJob
        {
            UserId = Uid,
            Type = AiJobType.Label,
            Status = AiJobStatus.Queued,
            Input = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { ["s3Key"] = key, ["photoId"] = photo.Id.ToString() }),
        };
        _db.ProductPhotos.Add(photo);
        _db.AiJobs.Add(job);
        await _db.SaveChangesAsync();
        _jobs.Enqueue<AiJobRunner>(x => x.ProcessLabelOcrAsync(job.Id, CancellationToken.None));
        return Ok(new { upload = new PresignResponse(presigned.Url, presigned.S3Key, presigned.ExpiresAt, presigned.Headers), jobId = job.Id });
    }
}

[Route("v1/ai-jobs")]
public class AiJobsController : BaseApiController
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _cu;
    public AiJobsController(AppDbContext db, ICurrentUser cu) { _db = db; _cu = cu; }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AiJobDto>> Get(Guid id)
    {
        var job = await _db.AiJobs.FirstOrDefaultAsync(j => j.Id == id && j.UserId == UserIdOrThrow(_cu));
        if (job == null) return NotFound();
        return new AiJobDto(job.Id, job.Type.ToString(), job.Status.ToString(), job.Input, job.Result, job.CreatedAt, job.CompletedAt);
    }
}
