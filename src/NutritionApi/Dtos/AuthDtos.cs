namespace NutritionApi.Dtos;

public record OidcLoginRequest(string IdToken);
public record EmailOtpRequest(string Email);
public record EmailOtpVerifyRequest(string Email, string Code);
public record PhoneOtpRequest(string Phone);
public record PhoneOtpVerifyRequest(string Phone, string Code);
public record RefreshRequest(string RefreshToken);
public record AuthResponse(Guid UserId, string AccessToken, string RefreshToken, DateTime AccessExpiresAt, DateTime RefreshExpiresAt, string DisplayName);
