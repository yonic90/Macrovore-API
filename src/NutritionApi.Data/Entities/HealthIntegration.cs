namespace NutritionApi.Data.Entities;

public class HealthIntegration
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    /// <summary>google_fit, apple_health, samsung_health, huawei_health, garmin, fitbit</summary>
    public string Provider { get; set; } = "";
    public Channel Channel { get; set; }
    public IntegrationStatus Status { get; set; } = IntegrationStatus.Pending;
    public string? AccessTokenEnc { get; set; }
    public string? RefreshTokenEnc { get; set; }
    public string? Scopes { get; set; }
    public DateTime? LastSyncAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User User { get; set; } = null!;
}
