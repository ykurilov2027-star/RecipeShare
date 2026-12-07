using RecipeShare.Models;

namespace RecipeShare.Application.Interfaces;

public interface IRefreshTokenRepository
{
    Task AddAsync(RefreshToken token, CancellationToken cancellationToken = default);

    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    Task RevokeAsync(string tokenHash, int userId, CancellationToken cancellationToken = default);
}
