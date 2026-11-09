using RecipeShare.Application.DTOs;

namespace RecipeShare.Application.Interfaces;

public interface IGeocodingService
{
    Task<Coordinates?> GeocodeAsync(
        string address,
        CancellationToken cancellationToken = default);
}
