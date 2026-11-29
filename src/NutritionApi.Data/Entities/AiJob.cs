namespace NutritionApi.Data.Entities;

public class AiJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public AiJobType Type { get; set; }
    public AiJobStatus Status { get; set; } = AiJobStatus.Queued;
    public string? Input { get; set; }   // jsonb
    public string? Result { get; set; }  // jsonb
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }

    public User User { get; set; } = null!;
}
