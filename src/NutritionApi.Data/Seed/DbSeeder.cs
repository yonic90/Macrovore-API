using Microsoft.EntityFrameworkCore;
using NutritionApi.Data.Entities;

namespace NutritionApi.Data.Seed;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        await db.Database.MigrateAsync();

        if (await db.Users.AnyAsync(u => u.Email == "demo@nutritionapi.local")) return;

        var demo = new User
        {
            Email = "demo@nutritionapi.local",
            EmailVerifiedAt = DateTime.UtcNow,
            DisplayName = "Demo User",
        };
        db.Users.Add(demo);
        db.AuthIdentities.Add(new AuthIdentity { UserId = demo.Id, Provider = AuthProvider.Email, Subject = "demo@nutritionapi.local" });
        db.UserProfiles.Add(new UserProfile
        {
            UserId = demo.Id,
            Sex = Sex.Male,
            BirthDate = new DateOnly(1990, 1, 1),
            HeightCm = 180,
            ActivityLevel = ActivityLevel.Moderate,
            Units = UnitSystem.Metric,
            Timezone = "UTC",
        });
        db.Goals.Add(new Goal { UserId = demo.Id, EffectiveFrom = DateOnly.FromDateTime(DateTime.UtcNow), TargetKcal = 2500, ProteinG = 150, CarbsG = 280, FatG = 80 });

        var oats = new Product
        {
            Barcode = "5012035901306",
            Name = "Rolled Oats",
            Brand = "Example Mills",
            Source = ProductSource.OpenFoodFacts,
            Verified = true,
            CreatedBy = demo.Id,
            Nutrients = new Nutrients { Kcal = 389, ProteinG = 16.9, CarbsG = 66.3, FatG = 6.9, FiberG = 10.6, SugarG = 1.0, SaturatedFatG = 1.2, SaltG = 0.01 },
        };
        var chicken = new Product
        {
            Barcode = "0000000000017",
            Name = "Chicken Breast, skinless",
            Brand = "Example Poultry",
            Source = ProductSource.UsdaFdc,
            Nutrients = new Nutrients { Kcal = 165, ProteinG = 31, CarbsG = 0, FatG = 3.6, FiberG = 0, SugarG = 0, SaturatedFatG = 1.0, SaltG = 0.07 },
        };
        var rice = new Product
        {
            Name = "White Rice, cooked",
            Brand = "Example Foods",
            Source = ProductSource.User,
            Nutrients = new Nutrients { Kcal = 130, ProteinG = 2.7, CarbsG = 28, FatG = 0.3, FiberG = 0.4, SugarG = 0.1, SaturatedFatG = 0.1, SaltG = 0.0 },
        };
        db.Products.AddRange(oats, chicken, rice);

        var recipe = new Recipe { UserId = demo.Id, Name = "Chicken & Rice Bowl", Servings = 2, Instructions = "Cook rice, grill chicken, combine." };
        db.Recipes.Add(recipe);
        db.RecipeItems.AddRange(
            new RecipeItem { RecipeId = recipe.Id, ProductId = chicken.Id, Grams = 200 },
            new RecipeItem { RecipeId = recipe.Id, ProductId = rice.Id, Grams = 300 });

        await db.SaveChangesAsync();

        // recompute recipe totals
        var items = await db.RecipeItems.Where(i => i.RecipeId == recipe.Id).ToListAsync();
        var products = await db.Products.Where(p => items.Select(i => i.ProductId).Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var total = new Nutrients();
        foreach (var i in items)
        {
            if (i.ProductId is { } pid && products.TryGetValue(pid, out var p) && p.Nutrients is { } n)
            {
                var s = n.ScaleTo(i.Grams);
                total = Nutrients.Sum(total, s);
            }
        }
        recipe.Total = System.Text.Json.JsonSerializer.Serialize(total);
        recipe.PerServing = System.Text.Json.JsonSerializer.Serialize(total.ScaleTo(100.0 / recipe.Servings * 100.0 / 100.0 * recipe.Servings == 0 ? 100 : 100)); // per-serving below
        var perServing = new Nutrients
        {
            Per = 100,
            Unit = "g",
            Kcal = total.Kcal / recipe.Servings,
            ProteinG = total.ProteinG / recipe.Servings,
            CarbsG = total.CarbsG / recipe.Servings,
            FatG = total.FatG / recipe.Servings,
            FiberG = total.FiberG / recipe.Servings,
            SugarG = total.SugarG / recipe.Servings,
            SaturatedFatG = total.SaturatedFatG / recipe.Servings,
            SaltG = total.SaltG / recipe.Servings,
        };
        recipe.PerServing = System.Text.Json.JsonSerializer.Serialize(perServing);
        await db.SaveChangesAsync();
    }
}
