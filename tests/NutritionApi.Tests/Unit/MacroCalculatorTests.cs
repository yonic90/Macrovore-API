using FluentAssertions;
using NutritionApi.Data.Entities;
using NutritionApi.Services;

namespace NutritionApi.Tests.Unit;

public class MacroCalculatorTests
{
    private static Nutrients Per100(double kcal, double p, double c, double f) =>
        new() { Per = 100, Unit = "g", Kcal = kcal, ProteinG = p, CarbsG = c, FatG = f, FiberG = 1, SugarG = 2, SaturatedFatG = 0.5, SaltG = 0.1 };

    [Fact]
    public void ForItem_ScalesPer100gToGrams()
    {
        var m = MacroCalculator.ForItem(250, Per100(200, 10, 20, 5));
        m.Kcal.Should().BeApproximately(500, 1e-9);
        m.ProteinG.Should().BeApproximately(25, 1e-9);
        m.CarbsG.Should().BeApproximately(50, 1e-9);
        m.FatG.Should().BeApproximately(12.5, 1e-9);
    }

    [Fact]
    public void ForItem_NullNutrients_ReturnsZeros()
    {
        var m = MacroCalculator.ForItem(100, null);
        m.Kcal.Should().Be(0);
        m.ProteinG.Should().Be(0);
    }

    [Fact]
    public void SumItems_Aggregates()
    {
        var items = new[]
        {
            new DiaryItem { Grams = 100, Kcal = 100, ProteinG = 5, CarbsG = 10, FatG = 2, FiberG = 1, SugarG = 3, SaltG = 0.1 },
            new DiaryItem { Grams = 50, Kcal = 50, ProteinG = 2.5, CarbsG = 5, FatG = 1, FiberG = 0.5, SugarG = 1.5, SaltG = 0.05 },
        };
        var sum = MacroCalculator.SumItems(items);
        sum.Kcal.Should().BeApproximately(150, 1e-9);
        sum.ProteinG.Should().BeApproximately(7.5, 1e-9);
        sum.SaltG.Should().BeApproximately(0.15, 1e-9);
    }

    [Fact]
    public void ComputeRecipe_TotalAndPerServing()
    {
        var items = new (double, Nutrients?)[]
        {
            (200, Per100(100, 10, 0, 0)),   // 200 kcal, 20 g protein
            (100, Per100(50, 0, 50, 0)),    // 50 kcal, 50 g carbs
        };
        var (totalJson, perJson) = MacroCalculator.ComputeRecipe(items, servings: 2);
        var total = System.Text.Json.JsonSerializer.Deserialize<Nutrients>(totalJson)!;
        var per = System.Text.Json.JsonSerializer.Deserialize<Nutrients>(perJson)!;
        total.Kcal.Should().BeApproximately(250, 1e-9);
        total.ProteinG.Should().BeApproximately(20, 1e-9);
        total.CarbsG.Should().BeApproximately(50, 1e-9);
        per.Kcal.Should().BeApproximately(125, 1e-9);
        per.ProteinG.Should().BeApproximately(10, 1e-9);
        per.CarbsG.Should().BeApproximately(25, 1e-9);
    }

    [Fact]
    public void Nutrients_ScaleTo_KeepsUnit()
    {
        var n = Per100(389, 16.9, 66.3, 6.9).ScaleTo(30);
        n.Per.Should().Be(30);
        n.Unit.Should().Be("g");
        n.Kcal.Should().BeApproximately(116.7, 1e-6);
    }
}
