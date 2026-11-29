namespace NutritionApi.Data.Entities;

public class MealPlan
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User User { get; set; } = null!;
    public ICollection<MealPlanItem> Items { get; set; } = new List<MealPlanItem>();
}

public class MealPlanItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PlanId { get; set; }
    public DateOnly DayDate { get; set; }
    public MealType MealType { get; set; }
    public Guid? RecipeId { get; set; }
    public Guid? ProductId { get; set; }
    public double? Grams { get; set; }
    public double? Servings { get; set; }

    public MealPlan Plan { get; set; } = null!;
    public Recipe? Recipe { get; set; }
    public Product? Product { get; set; }
}
