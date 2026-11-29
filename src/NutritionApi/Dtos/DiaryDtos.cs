namespace NutritionApi.Dtos;

public record DiaryItemInput(Guid? ProductId, Guid? RecipeId, string? CustomName, double Grams);
public record CreateDiaryEntryRequest(DateTime EatenAt, string MealType, string? Note, string ClientId, List<DiaryItemInput> Items);
public record UpdateDiaryEntryRequest(DateTime? EatenAt, string? MealType, string? Note, List<DiaryItemInput>? Items);
public record DiaryItemDto(Guid Id, Guid? ProductId, Guid? RecipeId, string? CustomName, double Grams, double Kcal, double ProteinG, double CarbsG, double FatG, double FiberG, double SugarG, double SaltG);
public record DiaryEntryDto(Guid Id, DateTime EatenAt, string MealType, string? Note, string ClientId, List<DiaryItemDto> Items, double TotalKcal)
{
    public static DiaryEntryDto From(Data.Entities.DiaryEntry e) => new(
        e.Id, e.EatenAt, e.MealType.ToString(), e.Note, e.ClientId,
        e.Items.Select(i => new DiaryItemDto(i.Id, i.ProductId, i.RecipeId, i.CustomName, i.Grams, i.Kcal, i.ProteinG, i.CarbsG, i.FatG, i.FiberG, i.SugarG, i.SaltG)).ToList(),
        e.Items.Sum(i => i.Kcal));
}

public record ParseRequest(string? Text, string? AudioUrl);
public record ParsedItemDto(string Name, double Grams, Guid? ProductId, double Kcal, double ProteinG, double CarbsG, double FatG);
public record ParseResponse(Guid JobId, List<ParsedItemDto> Items);
public record QuickAddRequest(string? Text, string? AudioUrl, DateTime? EatenAt, string MealType, string ClientId);
public record QuickAddResponse(Guid EntryId, List<DiaryItemDto> Items);
public record ConfirmParseRequest(Guid JobId, List<ConfirmItem> Items, DateTime EatenAt, string MealType, string ClientId);
public record ConfirmItem(Guid? ProductId, string? CustomName, double Grams, double Kcal, double ProteinG, double CarbsG, double FatG, double FiberG, double SugarG, double SaltG);
