using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using NutritionApi.Data;
using NutritionApi.Data.Entities;

namespace NutritionApi.Services;

/// <summary>Builds FHIR-style export bundles: diary days -> Observations (energy, protein, carbs, fat, fiber, sugar, sodium),
/// weights -> body weight observations, activities -> active energy.</summary>
public interface IExportBuilder
{
    Task<string> BuildFhirBundleAsync(Guid userId, DateTime from, DateTime to, CancellationToken ct = default);
}

public class FhirExportBuilder : IExportBuilder
{
    private readonly AppDbContext _db;
    public FhirExportBuilder(AppDbContext db) => _db = db;

    public async Task<string> BuildFhirBundleAsync(Guid userId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        var entries = await _db.DiaryEntries
            .Include(e => e.Items)
            .Where(e => e.UserId == userId && e.DeletedAt == null && e.EatenAt >= from && e.EatenAt < to)
            .ToListAsync(ct);

        var byDay = entries
            .GroupBy(e => DateOnly.FromDateTime(e.EatenAt.ToUniversalTime()))
            .OrderBy(g => g.Key);

        var observations = new List<Dictionary<string, object?>>();
        foreach (var day in byDay)
        {
            var items = day.SelectMany(e => e.Items).ToList();
            void Add(string code, string display, double value, string unit, string ucum)
            {
                observations.Add(new Dictionary<string, object?>
                {
                    ["resourceType"] = "Observation",
                    ["status"] = "final",
                    ["code"] = new { coding = new[] { new { system = "http://loinc.org", code, display } } },
                    ["effectiveDateTime"] = day.Key.ToString("yyyy-MM-dd"),
                    ["valueQuantity"] = new { value, unit, system = "http://unitsofmeasure.org", code = ucum },
                });
            }
            Add("9050-1", "Energy", items.Sum(i => i.Kcal), "kcal", "kcal");
            Add("8302-2", "Protein", items.Sum(i => i.ProteinG), "g", "g");
            Add("8480-5", "Carbohydrate", items.Sum(i => i.CarbsG), "g", "g");
            Add("8530-7", "Total fat", items.Sum(i => i.FatG), "g", "g");
            Add("9050-1x-fiber", "Fiber", items.Sum(i => i.FiberG), "g", "g");
            Add("2000-0", "Sugars", items.Sum(i => i.SugarG), "g", "g");
            Add("1920-0", "Sodium", items.Sum(i => i.SaltG) * 400, "mg", "mg"); // salt g -> sodium mg (salt = 2.5x sodium)
        }

        var weights = await _db.WeightEntries
            .Where(w => w.UserId == userId && w.MeasuredAt >= from && w.MeasuredAt < to)
            .OrderBy(w => w.MeasuredAt).ToListAsync(ct);
        foreach (var w in weights)
            observations.Add(new Dictionary<string, object?>
            {
                ["resourceType"] = "Observation",
                ["status"] = "final",
                ["code"] = new { coding = new[] { new { system = "http://loinc.org", code = "29463-7", display = "Body weight" } } },
                ["effectiveDateTime"] = w.MeasuredAt.ToUniversalTime().ToString("O"),
                ["valueQuantity"] = new { value = w.Kg, unit = "kg", system = "http://unitsofmeasure.org", code = "kg" },
            });

        var activities = await _db.ActivityEntries
            .Where(a => a.UserId == userId && a.StartedAt >= from && a.StartedAt < to)
            .OrderBy(a => a.StartedAt).ToListAsync(ct);
        foreach (var a in activities)
            observations.Add(new Dictionary<string, object?>
            {
                ["resourceType"] = "Observation",
                ["status"] = "final",
                ["code"] = new { coding = new[] { new { system = "http://loinc.org", code = "41981-2", display = "Active energy burned" } } },
                ["effectiveDateTime"] = a.StartedAt.ToUniversalTime().ToString("O"),
                ["valueQuantity"] = new { value = a.KcalBurned, unit = "kcal", system = "http://unitsofmeasure.org", code = "kcal" },
                ["component"] = new[] { new { code = new { text = "activity" }, valueString = a.Type } },
            });

        var bundle = new
        {
            resourceType = "Bundle",
            type = "collection",
            id = Guid.NewGuid().ToString(),
            timestamp = DateTime.UtcNow.ToString("O"),
            entry = observations.Select(o => new { resource = o }).ToArray(),
        };
        return JsonSerializer.Serialize(bundle, new JsonSerializerOptions { WriteIndented = true });
    }
}
