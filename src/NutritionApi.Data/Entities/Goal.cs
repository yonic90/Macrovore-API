namespace NutritionApi.Data.Entities;

public class Goal
{
    public Guid UserId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public int TargetKcal { get; set; }
    public double ProteinG { get; set; }
    public double CarbsG { get; set; }
    public double FatG { get; set; }

    public User User { get; set; } = null!;
}
