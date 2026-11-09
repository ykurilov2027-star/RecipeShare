using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RecipeShare.Application.DTOs;
using RecipeShare.Infrastructure.Geocoding;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class GeoapifyGeocodingServiceTests
{
    [Fact]
    public async Task GeocodeAsync_WhenGeoapifyReturnsFeature_ReturnsCoordinatesAndEscapesAddress()
    {
        using var server = WireMockServer.Start();
        server.Given(Request.Create()
                .WithPath("/v1/geocode/search")
                .WithParam("text", "10 Main St & 1st Ave")
                .WithParam("apiKey", "test-key")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"features":[{"properties":{"lat":40.7128,"lon":-74.006}}]}"""));
        var service = CreateService(GetServerUrl(server));

        var coordinates = await service.GeocodeAsync("10 Main St & 1st Ave");

        Assert.Equal(new Coordinates(40.7128, -74.006), coordinates);
    }

    [Fact]
    public async Task GeocodeAsync_WhenNoFeaturesAreReturned_ReturnsNull()
    {
        using var server = WireMockServer.Start();
        server.Given(Request.Create().WithPath("/v1/geocode/search").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"features":[]}"""));
        var service = CreateService(GetServerUrl(server));

        Assert.Null(await service.GeocodeAsync("unknown place"));
    }

    [Fact]
    public async Task GeocodeAsync_WhenRateLimited_ThrowsHttpRequestException()
    {
        using var server = WireMockServer.Start();
        server.Given(Request.Create().WithPath("/v1/geocode/search").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(429));
        var service = CreateService(GetServerUrl(server));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(
            () => service.GeocodeAsync("some address"));

        Assert.Equal(System.Net.HttpStatusCode.TooManyRequests, exception.StatusCode);
    }

    [Fact]
    public async Task GeocodeAsync_WhenRequestTimesOut_ThrowsTimeoutException()
    {
        using var server = WireMockServer.Start();
        server.Given(Request.Create().WithPath("/v1/geocode/search").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithDelay(TimeSpan.FromMilliseconds(300))
                .WithBody("""{"features":[]}"""));
        var service = CreateService(GetServerUrl(server), timeout: TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAsync<TimeoutException>(
            () => service.GeocodeAsync("some address"));
    }

    [Fact]
    public async Task GeocodeAsync_CachesPositiveAndNegativeResults()
    {
        using var server = WireMockServer.Start();
        server.Given(Request.Create().WithPath("/v1/geocode/search").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"features":[{"properties":{"lat":51.5,"lon":-0.12}}]}"""));
        var service = CreateService(GetServerUrl(server));

        var firstResult = await service.GeocodeAsync("London");
        var cachedResult = await service.GeocodeAsync(" london ");

        Assert.Equal(firstResult, cachedResult);
        Assert.Single(server.LogEntries);
    }

    [Fact]
    public async Task GeocodeAsync_CachesNegativeResults()
    {
        using var server = WireMockServer.Start();
        server.Given(Request.Create().WithPath("/v1/geocode/search").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"features":[]}"""));
        var service = CreateService(GetServerUrl(server));

        Assert.Null(await service.GeocodeAsync("unknown place"));
        Assert.Null(await service.GeocodeAsync("UNKNOWN PLACE"));
        Assert.Single(server.LogEntries);
    }

    private static string GetServerUrl(WireMockServer server) =>
        server.Url ?? throw new InvalidOperationException("WireMock did not expose a server URL.");

    private static GeoapifyGeocodingService CreateService(
        string baseUrl,
        TimeSpan? timeout = null)
    {
        var client = new HttpClient { Timeout = timeout ?? TimeSpan.FromSeconds(2) };
        var options = new GeocodingOptions
        {
            BaseUrl = $"{baseUrl}/v1/geocode/search",
            ApiKey = "test-key"
        };
        return new GeoapifyGeocodingService(
            client,
            new MemoryCache(new MemoryCacheOptions()),
            Microsoft.Extensions.Options.Options.Create(options),
            NullLogger<GeoapifyGeocodingService>.Instance);
    }
}
