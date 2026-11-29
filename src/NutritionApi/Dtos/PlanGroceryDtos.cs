namespace NutritionApi.Dtos;

public record CreateMealPlanRequest(string Name, DateOnly StartDate, DateOnly EndDate);
public record UpdateMealPlanRequest(string? Name, DateOnly? StartDate, DateOnly? EndDate);
public record MealPlanItemInput(DateOnly DayDate, string MealType, Guid? RecipeId, Guid? ProductId, double? Grams, double? Servings);
public record MealPlanItemDto(Guid Id, DateOnly DayDate, string MealType, Guid? RecipeId, Guid? ProductId, double? Grams, double? Servings);
public record MealPlanDto(Guid Id, string Name, DateOnly StartDate, DateOnly EndDate, List<MealPlanItemDto> Items, DateTime CreatedAt);

public record CreateGroceryListRequest(string Name);
public record UpdateGroceryListRequest(string? Name);
public record AddGroceryItemRequest(Guid? ProductId, string Name, double? Grams);
public record GroceryItemDto(Guid Id, Guid? ProductId, string Name, double? Grams, bool Checked);
public record GroceryListDto(Guid Id, string Name, Guid? CreatedFromPlanId, List<GroceryItemDto> Items, DateTime CreatedAt);
public record PatchGroceryItemRequest(bool? Checked, string? Name, double? Grams);
