namespace NutritionApi.Dtos;

public record DailyStatsDto(DateOnly Date, double KcalIn, double KcalOut, double NetKcal, double ProteinG, double CarbsG, double FatG, double FiberG, double SugarG, double SaltG, double? WeightKg, int? TargetKcal, double? ProteinTarget, double? CarbsTarget, double? FatTarget);
public record WeightPointDto(DateTime At, double Kg, double? Ma7);
public record WeightStatsDto(List<WeightPointDto> Points);
public record ProgressDto(string Period, double AvgKcalIn, double AvgKcalOut, double AvgNet, double StartWeight, double EndWeight, double WeightDelta, double AvgProtein, double AvgCarbs, double AvgFat);
