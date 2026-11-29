namespace NutritionApi.Dtos;

public record WeightInput(DateTime MeasuredAt, double Kg, string Source, string? ClientId);
public record WeightDto(Guid Id, DateTime MeasuredAt, double Kg, string Source, string? ClientId);
public record ActivityInput(DateTime StartedAt, int DurationS, string Type, double KcalBurned, string Source, string? ExternalId);
public record ActivityDto(Guid Id, DateTime StartedAt, int DurationS, string Type, double KcalBurned, string Source, string? ExternalId);

public record ProviderInfo(string Provider, string Channel, string[] Scopes);
public record ConnectRequest(string? RedirectUri);
public record ConnectResponse(Guid IntegrationId, string AuthorizeUrl);
public record PushPayload(List<PushWeight> Weights, List<PushNutrition> Nutrition, List<PushActivity> Activities);
public record PushWeight(DateTime At, double Kg, string? ClientId);
public record PushNutrition(DateTime At, string MealType, List<PushFood> Foods);
public record PushFood(string? Name, double Grams, double Kcal, double ProteinG, double CarbsG, double FatG);
public record PushActivity(DateTime StartedAt, int DurationS, string Type, double KcalBurned, string ExternalId);

public record ExportDto(Guid Id, string TargetProvider, string Status, DateTime RequestedAt, DateTime? CompletedAt, string? DownloadUrl);
