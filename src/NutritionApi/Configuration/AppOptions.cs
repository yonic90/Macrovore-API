namespace NutritionApi.Configuration;

public class JwtOptions
{
    public string Issuer { get; set; } = "NutritionApi";
    public string Audience { get; set; } = "NutritionApi";
    /// <summary>Symmetric signing key (dev). In prod use an asymmetric key from KMS/secret store.</summary>
    public string Key { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 30;
}

public class AesOptions
{
    /// <summary>Base64 32-byte key for AES-256-GCM of integration tokens. KMS in prod.</summary>
    public string KeyBase64 { get; set; } = "";
}

public class S3Options
{
    public string Endpoint { get; set; } = "";      // MinIO endpoint in dev; empty = AWS
    public string Region { get; set; } = "us-east-1";
    public string AccessKey { get; set; } = "";
    public string SecretKey { get; set; } = "";
    public string Bucket { get; set; } = "nutritionapi";
    public string PublicBaseUrl { get; set; } = "";
    /// <summary>Use in-memory fake storage (tests / offline dev).</summary>
    public bool UseFake { get; set; } = false;
    public int PresignPutMinutes { get; set; } = 15;
    public long MaxUploadBytes { get; set; } = 10 * 1024 * 1024;
    public string[] AllowedContentTypes { get; set; } = { "image/jpeg", "image/png", "image/webp", "audio/mpeg", "audio/wav", "audio/ogg", "audio/mp4" };
}

public class ExternalApisOptions
{
    public string OpenFoodFactsBaseUrl { get; set; } = "https://world.openfoodfacts.org";
    public string OpenFoodFactsUserAgent { get; set; } = "NutritionApi/1.0 (contact: admin@example.com)";
    public string UsdaFdcBaseUrl { get; set; } = "https://api.nal.usda.gov/fdc/v1";
    public string UsdaApiKey { get; set; } = ""; // api.data.gov key
    public int TimeoutSeconds { get; set; } = 10;
    public int RetryCount { get; set; } = 3;
}

public class AuthOptions
{
    /// <summary>Dev-only: accept OIDC id_tokens without signature verification (mock IdP).</summary>
    public bool MockOidc { get; set; } = false;
    public string GoogleJwksUrl { get; set; } = "https://www.googleapis.com/oauth2/v3/certs";
    public string GoogleIssuer { get; set; } = "https://accounts.google.com";
    public string AppleJwksUrl { get; set; } = "https://appleid.apple.com/auth/keys";
    public string AppleIssuer { get; set; } = "https://appleid.apple.com";
    /// <summary>Dev-only OTP code shown in logs instead of sending SMS/email.</summary>
    public bool MockOtp { get; set; } = false;
    public int OtpTtlMinutes { get; set; } = 10;
    public int OtpLength { get; set; } = 6;
}

public class HangfireOptions
{
    public bool RunServerInWeb { get; set; } = false;
    public string[] Queues { get; set; } = { "ai-jobs", "health-sync", "health-export", "default" };
}

public class SeedOptions
{
    public bool Enabled { get; set; } = false;
}

public class HealthOptions
{
    /// <summary>Dev-only: accept unsigned on-device health push payloads.</summary>
    public bool AllowUnsignedDevPush { get; set; } = false;
    public string PushSignatureSecret { get; set; } = "";
}

public class AppOptions
{
    public JwtOptions Jwt { get; set; } = new();
    public AesOptions Aes { get; set; } = new();
    public S3Options S3 { get; set; } = new();
    public ExternalApisOptions ExternalApis { get; set; } = new();
    public AuthOptions Auth { get; set; } = new();
    public HangfireOptions Hangfire { get; set; } = new();
    public SeedOptions Seed { get; set; } = new();
    public HealthOptions Health { get; set; } = new();
}
