using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Http;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;

namespace RecipeShare.Infrastructure.Geocoding;

public sealed class GeoapifyGeocodingService(
    HttpClient httpClient,
    IMemoryCache memoryCache,
    IOptions<GeocodingOptions> options,
    ILogger<GeoapifyGeocodingService> logger) : IGeocodingService
{
    public async Task<Coordinates?> GeocodeAsync(
        string address,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);

        var normalizedAddress = address.Trim();
        var cacheKey = $"geoapify:{normalizedAddress.ToUpperInvariant()}";
        if (memoryCache.TryGetValue(cacheKey, out CacheEntry? cached))
        {
            return cached!.Coordinates;
        }

        var settings = options.Value;
        var separator = settings.BaseUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        var requestUri =
            $"{settings.BaseUrl}{separator}text={Uri.EscapeDataString(normalizedAddress)}" +
            $"&apiKey={Uri.EscapeDataString(settings.ApiKey)}&format=json";

        Coordinates? coordinates;
        try
        {
            using var response = await httpClient.GetAsync(
                requestUri,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            if ((int)response.StatusCode == StatusCodes.Status429TooManyRequests)
            {
                logger.LogWarning("Geoapify rate limit reached while geocoding an address.");
            }

            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(
                stream,
                cancellationToken: cancellationToken);
            coordinates = ReadCoordinates(document.RootElement);
        }
        catch (OperationCanceledException exception)
            when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Geoapify request timed out.");
            throw new TimeoutException("The Geoapify geocoding request timed out.", exception);
        }
        catch (HttpRequestException exception)
        {
            logger.LogError(exception, "Geoapify geocoding request failed.");
            throw;
        }

        var cacheDuration = coordinates is null
            ? settings.NegativeCacheDurationMinutes
            : settings.CacheDurationMinutes;
        memoryCache.Set(
            cacheKey,
            new CacheEntry(coordinates),
            new MemoryCacheEntryOptions()
                .SetSize(1)
                .SetAbsoluteExpiration(TimeSpan.FromMinutes(cacheDuration)));

        return coordinates;
    }

    private static Coordinates? ReadCoordinates(JsonElement root)
    {
        if (!root.TryGetProperty("features", out var features) ||
            features.ValueKind != JsonValueKind.Array ||
            features.GetArrayLength() == 0)
        {
            return null;
        }

        var properties = features[0].GetProperty("properties");
        var latitude = properties.GetProperty("lat").GetDouble();
        var longitude = properties.GetProperty("lon").GetDouble();
        if (!double.IsFinite(latitude) ||
            !double.IsFinite(longitude) ||
            latitude is < -90 or > 90 ||
            longitude is < -180 or > 180)
        {
            throw new JsonException("Geoapify returned coordinates outside valid ranges.");
        }

        return new Coordinates(latitude, longitude);
    }

    private sealed record CacheEntry(Coordinates? Coordinates);
}
