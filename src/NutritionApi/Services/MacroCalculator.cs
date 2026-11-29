using NutritionApi.Data.Entities;

namespace NutritionApi.Services;

/// <summary>Pure macro computation helpers (unit-tested).</summary>
public static class MacroCalculator
{
    /// <summary>Compute the macro snapshot for a diary item from a product or custom nutrients.</summary>
    public static (double Kcal, double ProteinG, double CarbsG, double FatG, double FiberG, double SugarG, double SaltG)
        ForItem(double grams, Nutrients? per100g)
    {
        if (per100g is null) return (0, 0, 0, 0, 0, 0, 0);
        var s = per100g.ScaleTo(grams);
        return (s.Kcal, s.ProteinG, s.CarbsG, s.FatG, s.FiberG, s.SugarG, s.SaltG);
    }

    /// <summary>Sum diary items into a totals object.</summary>
    public static Nutrients SumItems(IEnumerable<DiaryItem> items) =>
        Nutrients.Sum(items.Select(i => new Nutrients
        {
            Per = i.Grams,
            Kcal = i.Kcal,
            ProteinG = i.ProteinG,
            CarbsG = i.CarbsG,
            FatG = i.FatG,
            FiberG = i.FiberG,
            SugarG = i.SugarG,
            SaltG = i.SaltG,
        }).ToArray());

    /// <summary>Recompute a recipe's Total and PerServing jsonb from its items + products.</summary>
    public static (string TotalJson, string PerServingJson) ComputeRecipe(IEnumerable<(double Grams, Nutrients? Nutrients)> items, double servings)
    {
        servings = servings <= 0 ? 1 : servings;
        var total = Nutrients.Sum(items.Select(i => i.Nutrients?.ScaleTo(i.Grams) ?? new Nutrients { Per = i.Grams }).ToArray());
        var per = total.ScaleTo(100.0); // normalize base
        per = new Nutrients
        {
            Per = 100,
            Unit = "g",
            Kcal = total.Kcal / servings,
            ProteinG = total.ProteinG / servings,
            CarbsG = total.CarbsG / servings,
            FatG = total.FatG / servings,
            FiberG = total.FiberG / servings,
            SugarG = total.SugarG / servings,
            SaturatedFatG = total.SaturatedFatG / servings,
            SaltG = total.SaltG / servings,
        };
        return (System.Text.Json.JsonSerializer.Serialize(total), System.Text.Json.JsonSerializer.Serialize(per));
    }
}
