namespace RecipeShare.Infrastructure.Authentication;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Secret { get; set; } = string.Empty;

    public string[] PreviousSecrets { get; set; } = [];

    public string Issuer { get; set; } = string.Empty;

    public int ExpiryMinutes { get; set; } = 15;
}
