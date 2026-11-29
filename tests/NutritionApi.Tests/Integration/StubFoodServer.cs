using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace NutritionApi.Tests.Integration;

/// <summary>Local stub for Open Food Facts v3 + USDA FDC endpoints (no real network in tests).</summary>
public class StubFoodServer : IAsyncDisposable
{
    private readonly WebApplication _app;
    public string BaseUrl { get; }

    public const string KnownBarcode = "5012035901306";

    public StubFoodServer()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();

        // Open Food Facts v3: GET /api/v3/product/{barcode}
        app.MapGet("/api/v3/product/{barcode}", (string barcode) =>
        {
            if (barcode != KnownBarcode) return Results.NotFound(new { status = 0 });
            return Results.Json(new
            {
                status = 1,
                product = new
                {
                    code = KnownBarcode,
                    product_name = "Stub Rolled Oats",
                    product_name_en = "Stub Rolled Oats",
                    brands = "StubBrand",
                    image_front_url = "https://img.example/oats.jpg",
                    nutriments = new Dictionary<string, double>
                    {
                        ["energy-kcal_100g"] = 350,
                        ["proteins_100g"] = 12,
                        ["carbohydrates_100g"] = 60,
                        ["fat_100g"] = 7,
                        ["fiber_100g"] = 9,
                        ["sugars_100g"] = 2,
                        ["saturated-fat_100g"] = 1.5,
                        ["salt_100g"] = 0.01,
                    },
                },
            });
        });

        // USDA FDC: GET /foods/search?query=...
        app.MapGet("/foods/search", (HttpContext ctx) =>
        {
            var query = ctx.Request.Query["query"].ToString();
            if (query.Contains("unknown")) return Results.Json(new { foods = Array.Empty<object>() });
            return Results.Json(new
            {
                foods = new[]
                {
                    new
                    {
                        fdcId = 123456,
                        description = "Stub FDC Chicken Breast",
                        brandOwner = "StubPoultry",
                        gtinUpc = "0000000000017",
                        foodNutrients = new[]
                        {
                            new { nutrientId = 1008, value = 165.0 },
                            new { nutrientId = 1003, value = 31.0 },
                            new { nutrientId = 1005, value = 0.0 },
                            new { nutrientId = 1004, value = 3.6 },
                            new { nutrientId = 1079, value = 0.0 },
                            new { nutrientId = 2000, value = 0.0 },
                            new { nutrientId = 1258, value = 1.0 },
                            new { nutrientId = 1093, value = 74.0 },
                        },
                    },
                },
            });
        });

        _app = app;
        _app.StartAsync().GetAwaiter().GetResult();
        BaseUrl = _app.Urls.First();
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
