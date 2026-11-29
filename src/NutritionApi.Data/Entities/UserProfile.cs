namespace NutritionApi.Data.Entities;

public enum Sex { Male, Female, Other }
public enum ActivityLevel { Sedentary, Light, Moderate, Active, VeryActive }
public enum UnitSystem { Metric, Imperial }

public class UserProfile
{
    public Guid UserId { get; set; }
    public Sex? Sex { get; set; }
    public DateOnly? BirthDate { get; set; }
    public double? HeightCm { get; set; }
    public ActivityLevel? ActivityLevel { get; set; }
    public UnitSystem Units { get; set; } = UnitSystem.Metric;
    public string Timezone { get; set; } = "UTC";

    public User User { get; set; } = null!;
}
