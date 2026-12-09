namespace RecipeShare.Application.Options;

public sealed class OAuthOptions
{
    public const string SectionName = "OAuth";

    public Dictionary<string, OAuthProviderOptions> Providers { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
}

public sealed class OAuthProviderOptions
{
    public bool Enabled { get; set; }

    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    public string AuthorizationEndpoint { get; set; } = string.Empty;

    public string TokenEndpoint { get; set; } = string.Empty;

    public string UserInfoEndpoint { get; set; } = string.Empty;

    public string? EmailsEndpoint { get; set; }

    public string[] Scopes { get; set; } = [];
}
