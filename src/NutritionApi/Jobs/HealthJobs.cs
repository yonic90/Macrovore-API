using System.Text.Json;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using NutritionApi.Data;
using NutritionApi.Data.Entities;
using NutritionApi.Services;

namespace NutritionApi.Jobs;

/// <summary>health-sync + health-export queues.</summary>
public class HealthJobRunner
{
    private readonly AppDbContext _db;
    private readonly IHealthSyncService _sync;
    private readonly IExportBuilder _exportBuilder;
    private readonly IS3StorageService _s3;
    private readonly ILogger<HealthJobRunner> _logger;

    public HealthJobRunner(AppDbContext db, IHealthSyncService sync, IExportBuilder exportBuilder, IS3StorageService s3, ILogger<HealthJobRunner> logger)
    { _db = db; _sync = sync; _exportBuilder = exportBuilder; _s3 = s3; _logger = logger; }

    /// <summary>Recurring: enqueue a sync job per active ServerOAuth integration.</summary>
    [Queue(JobQueues.HealthSync)]
    public async Task SyncAllActiveAsync(CancellationToken ct = default)
    {
        var active = await _db.HealthIntegrations
            .Where(i => i.Status == IntegrationStatus.Active && i.Channel == Channel.ServerOAuth)
            .Select(i => new { i.UserId, i.Provider })
            .ToListAsync(ct);
        foreach (var i in active)
            BackgroundJob.Enqueue<HealthJobRunner>(x => x.SyncProviderAsync(i.UserId, i.Provider, CancellationToken.None));
    }

    [Queue(JobQueues.HealthSync)]
    [AutomaticRetry(Attempts = 3, OnAttemptsExceeded = AttemptsExceededAction.Delete)]
    public async Task SyncProviderAsync(Guid userId, string provider, CancellationToken ct = default)
    {
        var n = await _sync.SyncProviderAsync(userId, provider, ct);
        _logger.LogInformation("Synced {Provider} for {UserId}: {Count} new records", provider, userId, n);
    }

    [Queue(JobQueues.HealthExport)]
    [AutomaticRetry(Attempts = 3, OnAttemptsExceeded = AttemptsExceededAction.Delete)]
    public async Task RunExportAsync(Guid exportId, CancellationToken ct = default)
    {
        var export = await _db.Exports.FirstAsync(e => e.Id == exportId, ct);
        export.Status = ExportStatus.Processing;
        await _db.SaveChangesAsync(ct);
        try
        {
            var to = DateTime.UtcNow;
            var from = to.AddYears(-10);
            var bundle = await _exportBuilder.BuildFhirBundleAsync(export.UserId, from, to, ct);
            var key = $"users/{export.UserId}/exports/{export.Id}.json";
            await using var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(bundle));
            await _s3.PutObjectAsync(key, ms, "application/fhir+json", ct);
            export.S3Key = key;
            export.Status = ExportStatus.Done;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Export {ExportId} failed", exportId);
            export.Status = ExportStatus.Failed;
        }
        export.CompletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
    }
}
