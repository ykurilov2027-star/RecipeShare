using RecipeShare.Models;

namespace RecipeShare.Application.Interfaces;

public interface IUserRepository
{
    Task<bool> IdentityExistsAsync(
        string normalizedUsername,
        string normalizedEmail,
        CancellationToken cancellationToken);

    Task AddAsync(User user, CancellationToken cancellationToken);

    Task<User?> GetByNormalizedLoginAsync(
        string normalizedLogin,
        CancellationToken cancellationToken);

    Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken);
}