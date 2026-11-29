namespace NutritionApi.Data.Entities;

/// <summary>
/// Nutrition data per 100 g, stored as jsonb.
/// </summary>
public class Nutrients
{
    public double Per { get; set; } = 100;
    public string Unit { get; set; } = "g";
    public double Kcal { get; set; }
    public double ProteinG { get; set; }
    public double CarbsG { get; set; }
    public double FatG { get; set; }
    public double FiberG { get; set; }
    public double SugarG { get; set; }
    public double SaturatedFatG { get; set; }
    public double SaltG { get; set; }

    /// <summary>Scale this per-100g payload to <paramref name="grams"/> and return a new instance.</summary>
    public Nutrients ScaleTo(double grams)
    {
        var f = grams / Per;
        return new Nutrients
        {
            Per = grams,
            Unit = Unit,
            Kcal = Kcal * f,
            ProteinG = ProteinG * f,
            CarbsG = CarbsG * f,
            FatG = FatG * f,
            FiberG = FiberG * f,
            SugarG = SugarG * f,
            SaturatedFatG = SaturatedFatG * f,
            SaltG = SaltG * f,
        };
    }

    public static Nutrients Sum(params Nutrients[] items)
    {
        var r = new Nutrients { Per = 100, Unit = "g" };
        foreach (var n in items)
        {
            r.Kcal += n.Kcal; r.ProteinG += n.ProteinG; r.CarbsG += n.CarbsG; r.FatG += n.FatG;
            r.FiberG += n.FiberG; r.SugarG += n.SugarG; r.SaturatedFatG += n.SaturatedFatG; r.SaltG += n.SaltG;
        }
        return r;
    }
}
