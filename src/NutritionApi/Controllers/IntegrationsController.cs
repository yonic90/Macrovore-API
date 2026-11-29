using System.Security.Cryptography;
using System.Text;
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
public class IntegrationsController : BaseApiController
{
    // provider -> channel
    public static readonly Dictionary<string, Channel> Providers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["google_fit"] = Channel.ServerOAuth,
        ["garmin"] = Channel.ServerOAuth,
        ["fitbit"] = Channel.ServerOAuth,
        ["apple_health"] = Channel.OnDevicePush,
        ["samsung_health"] = Channel.OnDevicePush,
        ["huawei_health"] = Channel.OnDevicePush,
    };

    private readonly AppDbContext _db;
    private readonly ICurrentUser _cu;
    private readonly IAesGcmCrypto _crypto;
    private readonly IBackgroundJobClient _jobs;
    private readonly IS3StorageService _s3;
    private readonly IAuditService _audit;
    private readonly HealthOptions _healthOpt;

    public IntegrationsController(AppDbContext db, ICurrentUser cu, IAesGcmCrypto crypto, IBackgroundJobClient jobs,
        IS3StorageService s3, IAuditService audit, IOptions<AppOptions> options)
    {
        _db = db; _cu = cu; _crypto = crypto; _jobs = jobs; _s3 = s3; _audit = audit; _healthOpt = options.Value.Health;
    }

    private Guid Uid => UserIdOrThrow(_cu);

    [HttpGet("integrations/providers")]
    public ActionResult<List<ProviderInfo>> GetProviders() =>
        Providers.Select(p => new ProviderInfo(p.Key, p.Value.ToString(), p.Value == Channel.ServerOAuth
            ? new[] { "fitness.activity.read", "fitness.body_measurement.read" }
            : new[] { "on-device SDK write" })).ToList();

    [HttpPost("integrations/{provider}/connect")]
    public async Task<ActionResult<ConnectResponse>> Connect(string provider, [FromBody] ConnectRequest? req)
    {
        if (!Providers.TryGetValue(provider, out var channel)) return NotFound(new { error = "Unknown provider" });
        var integration = await _db.HealthIntegrations.FirstOrDefaultAsync(i => i.UserId == Uid && i.Provider == provider);
        if (integration == null)
        {
            integration = new HealthIntegration { UserId = Uid, Provider = provider, Channel = channel, Status = IntegrationStatus.Pending };
            _db.HealthIntegrations.Add(integration);
        }
        integration.Channel = channel;
        integration.Status = IntegrationStatus.Pending;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(Uid, "integration.connect", "HealthIntegration", integration.Id.ToString());
        // Dev: mock authorize URL. Prod: real OAuth authorize URL per provider.
        var url = channel == Channel.ServerOAuth
            ? $"https://provider.example/{provider}/authorize?client_id=NUTRITIONAPI&redirect_uri={Uri.EscapeDataString(req?.RedirectUri ?? "nutritionapi://callback")}"
            : $"nutritionapi://link/{provider}";
        return Ok(new ConnectResponse(integration.Id, url));
    }

    /// <summary>OAuth callback (ServerOAuth). Dev mock: stores encrypted dummy tokens.</summary>
    [HttpGet("integrations/{provider}/callback")]
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    public async Task<IActionResult> Callback(string provider, [FromQuery] string? code, [FromQuery] string? state)
    {
        if (!Providers.TryGetValue(provider, out var channel)) return NotFound();
        // In prod the OAuth state maps to a user; dev mock requires userId in state for the demo flow.
        if (!Guid.TryParse(state, out var userId)) return BadRequest(new { error = "Missing/invalid state" });
        var integration = await _db.HealthIntegrations.FirstOrDefaultAsync(i => i.UserId == userId && i.Provider == provider);
        if (integration == null) return NotFound();
        if (channel == Channel.ServerOAuth)
        {
            integration.AccessTokenEnc = _crypto.Encrypt($"mock-access-{provider}-{code}");
            integration.RefreshTokenEnc = _crypto.Encrypt($"mock-refresh-{provider}-{code}");
            integration.Scopes = "fitness.activity.read fitness.body_measurement.read";
        }
        integration.Status = IntegrationStatus.Active;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(userId, "integration.callback", "HealthIntegration", integration.Id.ToString());
        return Ok(new { provider, status = integration.Status.ToString() });
    }

    [HttpPost("integrations/{provider}/sync")]
    public async Task<IActionResult> Sync(string provider)
    {
        var integration = await _db.HealthIntegrations.FirstOrDefaultAsync(i => i.UserId == Uid && i.Provider == provider);
        if (integration == null) return NotFound();
        _jobs.Enqueue<HealthJobRunner>(x => x.SyncProviderAsync(Uid, provider, CancellationToken.None));
        return Ok(new { queued = true, queue = JobQueues.HealthSync });
    }

    /// <summary>Request a data export to a provider -> Export job (FHIR-style bundle -> S3).</summary>
    [HttpPost("integrations/{provider}/export")]
    public async Task<ActionResult<ExportDto>> Export(string provider)
    {
        if (!Providers.ContainsKey(provider)) return NotFound();
        var export = new Export { UserId = Uid, TargetProvider = provider, Status = ExportStatus.Queued };
        _db.Exports.Add(export);
        await _db.SaveChangesAsync();
        _jobs.Enqueue<HealthJobRunner>(x => x.RunExportAsync(export.Id, CancellationToken.None));
        await _audit.LogAsync(Uid, "export.requested", "Export", export.Id.ToString());
        return Ok(ToDto(export, null));
    }

    [HttpGet("exports/{id:guid}")]
    public async Task<ActionResult<ExportDto>> GetExport(Guid id)
    {
        var e = await _db.Exports.FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        if (e == null) return NotFound();
        string? url = null;
        if (e.Status == ExportStatus.Done && e.S3Key != null)
            url = await _s3.CreatePresignedGetAsync(e.S3Key, TimeSpan.FromHours(1));
        return Ok(ToDto(e, url));
    }

    /// <summary>
    /// On-device push (Apple HealthKit / Samsung / Huawei SDK writes here).
    /// Expects header X-Push-Signature: HMAC-SHA256 of raw body with Health:PushSignatureSecret (dev: unsigned allowed).
    /// </summary>
    [HttpPost("health/push")]
    public async Task<IActionResult> HealthPush([FromBody] PushPayload payload)
    {
        if (!_healthOpt.AllowUnsignedDevPush)
        {
            var sig = Request.Headers["X-Push-Signature"].ToString();
            if (string.IsNullOrEmpty(sig) || !VerifySignature(sig)) return Unauthorized(new { error = "Bad signature" });
        }

        var count = 0;
        foreach (var w in payload.Weights)
        {
            if (!string.IsNullOrEmpty(w.ClientId) && await _db.WeightEntries.AnyAsync(x => x.UserId == Uid && x.ClientId == w.ClientId)) continue;
            _db.WeightEntries.Add(new WeightEntry
            {
                UserId = Uid,
                MeasuredAt = w.At.ToUniversalTime(),
                Kg = w.Kg,
                Source = WeightSource.Health,
                ClientId = w.ClientId,
            });
            count++;
        }
        foreach (var n in payload.Nutrition)
        {
            var entry = new DiaryEntry
            {
                UserId = Uid,
                EatenAt = n.At.ToUniversalTime(),
                MealType = Enum.Parse<MealType>(n.MealType, true),
                ClientId = $"push-{Uid:N}-{n.At:O}",
                Note = "Health push",
            };
            foreach (var f in n.Foods)
                entry.Items.Add(new DiaryItem
                {
                    EntryId = entry.Id,
                    CustomName = f.Name,
                    Grams = f.Grams,
                    Kcal = f.Kcal,
                    ProteinG = f.ProteinG,
                    CarbsG = f.CarbsG,
                    FatG = f.FatG,
                });
            _db.DiaryEntries.Add(entry);
            count++;
        }
        foreach (var a in payload.Activities)
        {
            var src = ActivitySource.Manual;
            if (await _db.ActivityEntries.AnyAsync(x => x.Source == src && x.ExternalId == a.ExternalId)) continue;
            _db.ActivityEntries.Add(new ActivityEntry
            {
                UserId = Uid,
                StartedAt = a.StartedAt.ToUniversalTime(),
                DurationS = a.DurationS,
                Type = a.Type,
                KcalBurned = a.KcalBurned,
                Source = src,
                ExternalId = a.ExternalId,
            });
            count++;
        }
        await _db.SaveChangesAsync();
        await _audit.LogAsync(Uid, "health.push", null, $"{count} records");
        return Ok(new { accepted = count });
    }

    private bool VerifySignature(string sig)
    {
        Request.EnableBuffering();
        using var reader = new StreamReader(Request.Body, Encoding.UTF8, leaveOpen: true);
        var body = reader.ReadToEndAsync().GetAwaiter().GetResult();
        Request.Body.Position = 0;
        var expected = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(_healthOpt.PushSignatureSecret), Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(sig.ToLowerInvariant()));
    }

    private static ExportDto ToDto(Export e, string? url) =>
        new(e.Id, e.TargetProvider, e.Status.ToString(), e.RequestedAt, e.CompletedAt, url);
}
