using Microsoft.EntityFrameworkCore;
using NutritionApi.Data;
using NutritionApi.Data.Entities;

namespace NutritionApi.Services;

/// <summary>
/// Pulls weight + activities from ServerOAuth providers (google_fit, garmin, fitbit...).
/// Dev mock returns deterministic samples; prod implements per-provider REST calls with decrypted tokens.
/// OnDevicePush providers (apple_health, samsung_health, huawei_health) are written by the mobile app via /v1/health/push.
/// </summary>
public interface IHealthSyncService
{
    Task<int> SyncProviderAsync(Guid userId, string provider, CancellationToken ct = default);
}

public class HealthSyncService : IHealthSyncService
{
    private readonly AppDbContext _db;
    private readonly IAesGcmCrypto _crypto;
    private readonly ILogger<HealthSyncService> _logger;

    public HealthSyncService(AppDbContext db, IAesGcmCrypto crypto, ILogger<HealthSyncService> logger)
    {
        _db = db; _crypto = crypto; _logger = logger;
    }

    public async Task<int> SyncProviderAsync(Guid userId, string provider, CancellationToken ct = default)
    {
        var integration = await _db.HealthIntegrations
            .FirstOrDefaultAsync(i => i.UserId == userId && i.Provider == provider, ct)
            ?? throw new KeyNotFoundException($"Integration {provider} not found");

        if (integration.Channel != Channel.ServerOAuth)
            throw new InvalidOperationException($"{provider} is an on-device push provider; sync via /v1/health/push");

        if (integration.Status != IntegrationStatus.Active)
            throw new InvalidOperationException($"{provider} is not active");

        // Verify we can decrypt tokens (proves key is configured); prod would call provider REST APIs here.
        if (!string.IsNullOrEmpty(integration.AccessTokenEnc))
        {
            try { _ = _crypto.Decrypt(integration.AccessTokenEnc); }
            catch (Exception ex) { _logger.LogError(ex, "Cannot decrypt access token for {Provider}", provider); }
        }

        // Mock pull: one weight sample + one activity per sync (deterministic-ish).
        var count = 0;
        var weightExt = $"{provider}-weight-{DateTime.UtcNow:yyyyMMddHH}";
        var hasWeight = await _db.WeightEntries.AnyAsync(w => w.UserId == userId && w.ClientId == weightExt, ct);
        if (!hasWeight)
        {
            _db.WeightEntries.Add(new WeightEntry
            {
                UserId = userId,
                MeasuredAt = DateTime.UtcNow,
                Kg = 70 + (DateTime.UtcNow.Day % 5) * 0.1,
                Source = WeightSource.Health,
                ClientId = weightExt,
            });
            count++;
        }

        var actExt = $"{provider}-act-{DateTime.UtcNow:yyyyMMddHH}";
        var hasAct = await _db.ActivityEntries.AnyAsync(a => a.Source.ToString() == MapSource(provider) && a.ExternalId == actExt, ct);
        if (!hasAct)
        {
            _db.ActivityEntries.Add(new ActivityEntry
            {
                UserId = userId,
                StartedAt = DateTime.UtcNow.AddHours(-1),
                DurationS = 1800,
                Type = "walking",
                KcalBurned = 120,
                Source = Enum.Parse<ActivitySource>(MapSource(provider)),
                ExternalId = actExt,
            });
            count++;
        }

        integration.LastSyncAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return count;
    }

    private static string MapSource(string provider) => provider switch
    {
        "google_fit" => "GoogleFit",
        "garmin" => "Garmin",
        "fitbit" => "Fitbit",
        _ => "Manual",
    };
}
