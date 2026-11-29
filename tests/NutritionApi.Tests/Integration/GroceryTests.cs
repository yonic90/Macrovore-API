using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using NutritionApi.Dtos;

namespace NutritionApi.Tests.Integration;

[Trait("Category", "Integration")]
public class GroceryTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public GroceryTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task MealPlan_ToGroceryList_AggregatesGrams()
    {
        var client = await _factory.CreateAuthorizedClientAsync("plan-user", "plan@example.com");

        // product: oats 389 kcal/100g
        var prodResp = await client.PostAsJsonAsync("/v1/products", new
        {
            name = "Plan Oats",
            nutrients = new { per = 100, unit = "g", kcal = 389, proteinG = 16.9, carbsG = 66.3, fatG = 6.9, fiberG = 10.6, sugarG = 1, saturatedFatG = 1.2, saltG = 0.01 },
        });
        var product = await prodResp.Content.ReadFromJsonAsync<ProductDto>();

        // recipe with 100 g oats, 2 servings
        var recResp = await client.PostAsJsonAsync("/v1/recipes", new { name = "Oat bowl", servings = 2 });
        var recipe = await recResp.Content.ReadFromJsonAsync<RecipeDto>();
        await client.PostAsJsonAsync($"/v1/recipes/{recipe!.Id}/items", new { productId = product!.Id, grams = 100 });
        var recipeAfter = await client.GetFromJsonAsync<RecipeDto>($"/v1/recipes/{recipe.Id}");
        recipeAfter!.Total.Should().Contain("\"Kcal\":389");
        recipeAfter.PerServing.Should().Contain("\"Kcal\":194.5");

        // plan with direct product 150 g + recipe x2 servings (=200 g oats)
        var start = DateOnly.FromDateTime(DateTime.UtcNow);
        var planResp = await client.PostAsJsonAsync("/v1/meal-plans", new { name = "Week 1", startDate = start, endDate = start.AddDays(6) });
        var plan = await planResp.Content.ReadFromJsonAsync<MealPlanDto>();
        var putItems = await client.PutAsJsonAsync($"/v1/meal-plans/{plan!.Id}/items", new[]
        {
            new MealPlanItemInput(start, "Breakfast", null, product.Id, 150, null),
            new MealPlanItemInput(start, "Snack", recipe.Id, null, null, 2.0),
        });
        putItems.StatusCode.Should().Be(HttpStatusCode.OK);

        // generate grocery list -> oats aggregated 150 + 200 = 350 g
        var grocery = await client.PostAsJsonAsync($"/v1/meal-plans/{plan.Id}/grocery-list", new { name = "List" });
        grocery.StatusCode.Should().Be(HttpStatusCode.OK);
        var list = await grocery.Content.ReadFromJsonAsync<GroceryListDto>();
        list!.CreatedFromPlanId.Should().Be(plan.Id);
        var oats = list.Items.Single(i => i.ProductId == product.Id);
        oats.Grams.Should().BeApproximately(350, 1e-6);

        // PATCH item checked
        var patch = await client.PatchAsJsonAsync($"/v1/grocery-items/{oats.Id}", new { @checked = true });
        patch.StatusCode.Should().Be(HttpStatusCode.OK);
        var patched = await patch.Content.ReadFromJsonAsync<GroceryItemDto>();
        patched!.Checked.Should().BeTrue();

        // log recipe to diary -> snapshot kcal = 389 (2 servings of 194.5)
        var log = await client.PostAsJsonAsync($"/v1/recipes/{recipe.Id}/log",
            new { eatenAt = DateTime.UtcNow, mealType = "Breakfast", clientId = "recipe-log-1", servings = 2 });
        log.StatusCode.Should().Be(HttpStatusCode.OK);
        var entry = await log.Content.ReadFromJsonAsync<DiaryEntryDto>();
        entry!.TotalKcal.Should().BeApproximately(389, 1e-6);
    }
}
