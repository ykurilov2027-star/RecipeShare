namespace RecipeShare.Infrastructure.Geocoding;

public sealed class GeocodingOptions
{
    public const string SectionName = "Geoapify";
    public const string DefaultBaseUrl = "https://api.geoapify.com/v1/geocode/search";

    public string BaseUrl { get; set; } = DefaultBaseUrl;

    public string ApiKey { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 5;

    public int CacheDurationMinutes { get; set; } = 60;

    public int NegativeCacheDurationMinutes { get; set; } = 10;

    public int CacheSize { get; set; } = 1000;
}
