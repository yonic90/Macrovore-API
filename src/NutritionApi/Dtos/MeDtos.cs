namespace NutritionApi.Dtos;

public record UserDto(Guid Id, string? Email, string? Phone, string DisplayName, bool EmailVerified, bool PhoneVerified, DateTime CreatedAt);
public record UpdateUserRequest(string DisplayName);
public record ProfileDto(string? Sex, DateOnly? BirthDate, double? HeightCm, string? ActivityLevel, string Units, string Timezone);
public record UpdateProfileRequest(string? Sex, DateOnly? BirthDate, double? HeightCm, string? ActivityLevel, string Units, string Timezone);
public record GoalDto(DateOnly EffectiveFrom, int TargetKcal, double ProteinG, double CarbsG, double FatG);
public record SetGoalRequest(DateOnly EffectiveFrom, int TargetKcal, double ProteinG, double CarbsG, double FatG);
