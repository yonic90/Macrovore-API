using FluentAssertions;
using NutritionApi.Services;

namespace NutritionApi.Tests.Unit;

public class OffMappingTests
{
    [Fact]
    public void ToNutrients_MapsOffFields()
    {
        var p = new OffProduct
        {
            Code = "123",
            ProductName = "Test",
            Nutriments = new Dictionary<string, double>
            {
                ["energy-kcal_100g"] = 250,
                ["proteins_100g"] = 12,
                ["carbohydrates_100g"] = 30,
                ["fat_100g"] = 8,
                ["fiber_100g"] = 4,
                ["sugars_100g"] = 10,
                ["saturated-fat_100g"] = 2,
                ["salt_100g"] = 1.2,
            },
        };
        var n = OpenFoodFactsClient.ToNutrients(p)!;
        n.Per.Should().Be(100);
        n.Unit.Should().Be("g");
        n.Kcal.Should().Be(250);
        n.ProteinG.Should().Be(12);
        n.CarbsG.Should().Be(30);
        n.FatG.Should().Be(8);
        n.FiberG.Should().Be(4);
        n.SugarG.Should().Be(10);
        n.SaturatedFatG.Should().Be(2);
        n.SaltG.Should().Be(1.2);
    }

    [Fact]
    public void ToNutrients_DerivesSaltFromSodium_WhenSaltMissing()
    {
        var p = new OffProduct
        {
            Nutriments = new Dictionary<string, double>
            {
                ["energy-kcal_100g"] = 100,
                ["sodium_100g"] = 0.4, // g -> salt = 0.4 * 2.5 = 1.0 g
            },
        };
        var n = OpenFoodFactsClient.ToNutrients(p)!;
        n.SaltG.Should().BeApproximately(1.0, 1e-9);
    }

    [Fact]
    public void ToNutrients_FallsBackToKJouleEnergy()
    {
        var p = new OffProduct { Nutriments = new() { ["energy_100g"] = 418.4 } };
        var n = OpenFoodFactsClient.ToNutrients(p)!;
        n.Kcal.Should().BeApproximately(100, 1e-6);
    }

    [Fact]
    public void ToNutrients_NullNutriments_ReturnsNull()
    {
        OpenFoodFactsClient.ToNutrients(new OffProduct()).Should().BeNull();
    }

    [Fact]
    public void ToProduct_MapsOffProductToLocalEntity()
    {
        var p = new OffProduct
        {
            Code = "5449000000996",
            ProductNameEn = "Stub Cola",
            ProductName = "Stub Cola FR",
            Brands = "StubBeverages",
            ImageFrontUrl = "https://img.example/cola.jpg",
            NutriScoreGrade = "e",
            Nutriments = new Dictionary<string, double> { ["energy-kcal_100g"] = 42, ["sugars_100g"] = 10.6 },
        };
        var product = OpenFoodFactsClient.ToProduct(p);
        product.Barcode.Should().Be("5449000000996");
        product.Name.Should().Be("Stub Cola"); // prefers _en
        product.Brand.Should().Be("StubBeverages");
        product.Source.Should().Be(NutritionApi.Data.Entities.ProductSource.OpenFoodFacts);
        product.Nutrients!.Kcal.Should().Be(42);
        product.Nutrients.SugarG.Should().Be(10.6);
    }

    [Fact]
    public void ToProduct_FallsBackToLocalizedName_AndNullBarcode()
    {
        var p = new OffProduct { ProductName = "Cola FR" };
        var product = OpenFoodFactsClient.ToProduct(p);
        product.Name.Should().Be("Cola FR");
        product.Barcode.Should().BeNull();
    }
}

public class FdcMappingTests
{
    private static FdcFood Food(params (int Id, double Value)[] nutrients) => new()
    {
        Description = "FDC test food",
        FoodNutrients = nutrients.Select(n => new FdcNutrient { NutrientId = n.Id, Value = n.Value }).ToList(),
    };

    [Fact]
    public void ToNutrients_MapsFdcNutrientIds()
    {
        var food = Food(
            (1008, 300),   // kcal
            (1003, 25),    // protein
            (1005, 40),    // carbs
            (1004, 10),    // fat
            (1079, 6),     // fiber
            (2000, 12),    // sugars
            (1258, 3),     // SFA
            (1093, 800));  // sodium mg -> salt = 800*2.5/1000 = 2.0 g
        var n = UsdaFdcClient.ToNutrients(food);
        n.Kcal.Should().Be(300);
        n.ProteinG.Should().Be(25);
        n.CarbsG.Should().Be(40);
        n.FatG.Should().Be(10);
        n.FiberG.Should().Be(6);
        n.SugarG.Should().Be(12);
        n.SaturatedFatG.Should().Be(3);
        n.SaltG.Should().BeApproximately(2.0, 1e-9);
    }

    [Fact]
    public void ToNutrients_MissingValues_DefaultToZero()
    {
        var n = UsdaFdcClient.ToNutrients(Food());
        n.Kcal.Should().Be(0);
        n.SaltG.Should().Be(0);
    }
}
