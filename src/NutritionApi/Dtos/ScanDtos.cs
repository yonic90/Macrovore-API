namespace NutritionApi.Dtos;

public record AiJobDto(Guid Id, string Type, string Status, string? Input, string? Result, DateTime CreatedAt, DateTime? CompletedAt);
public record LabelScanRequest(string ContentType, long SizeBytes); // presign upload of label photo
