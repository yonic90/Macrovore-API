namespace NutritionApi.Data.Entities;

public class Export
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string TargetProvider { get; set; } = "";
    public ExportStatus Status { get; set; } = ExportStatus.Queued;
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
    public string? S3Key { get; set; }

    public User User { get; set; } = null!;
}
