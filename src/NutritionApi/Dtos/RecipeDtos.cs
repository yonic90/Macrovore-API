namespace NutritionApi.Dtos;

public record RecipeItemInput(Guid? ProductId, string? CustomName, double Grams);
public record CreateRecipeRequest(string Name, double Servings, string? Instructions, string? ImageUrl);
public record UpdateRecipeRequest(string? Name, double? Servings, string? Instructions, string? ImageUrl);
public record AddRecipeItemRequest(Guid? ProductId, string? CustomName, double Grams);
public record RecipeItemDto(Guid Id, Guid? ProductId, string? CustomName, double Grams);
public record RecipeDto(Guid Id, string Name, double Servings, string? Instructions, string? ImageUrl, string? Total, string? PerServing, List<RecipeItemDto> Items, DateTime CreatedAt);
public record LogRecipeRequest(DateTime EatenAt, string MealType, string ClientId, double Servings);
