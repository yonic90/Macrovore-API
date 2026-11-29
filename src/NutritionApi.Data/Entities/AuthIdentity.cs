namespace NutritionApi.Data.Entities;

public class AuthIdentity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public AuthProvider Provider { get; set; }
    /// <summary>Subject claim from the external IdP (sub for OIDC, phone number, email...).</summary>
    public string Subject { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User User { get; set; } = null!;
}
