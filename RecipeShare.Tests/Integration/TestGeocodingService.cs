using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;

namespace RecipeShare.Tests.Integration;

public sealed class TestGeocodingService : IGeocodingService
{
    public Task<Coordinates?> GeocodeAsync(
        string address,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Coordinates?>(address.Contains("updated", StringComparison.OrdinalIgnoreCase)
            ? new Coordinates(51.5074, -0.1278)
            : address.Contains("test", StringComparison.OrdinalIgnoreCase)
                ? new Coordinates(40.7128, -74.006)
                : null);
}
