namespace NutritionApi.Data.Entities;

public class ActivityEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public DateTime StartedAt { get; set; }
    public int DurationS { get; set; }
    public string Type { get; set; } = "";
    public double KcalBurned { get; set; }
    public ActivitySource Source { get; set; } = ActivitySource.Manual;
    public string? ExternalId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User User { get; set; } = null!;
}
