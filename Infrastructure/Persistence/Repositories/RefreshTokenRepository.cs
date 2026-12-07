using Microsoft.EntityFrameworkCore;
using RecipeShare.Application.Interfaces;
using RecipeShare.Data;
using RecipeShare.Domain.Exceptions;
using RecipeShare.Models;

namespace RecipeShare.Infrastructure.Persistence.Repositories;

public sealed class RefreshTokenRepository(AppDbContext dbContext) : IRefreshTokenRepository
{
    public async Task AddAsync(RefreshToken token, CancellationToken cancellationToken = default)
    {
        dbContext.RefreshTokens.Add(token);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new InvalidRefreshTokenException();
        }
    }

    public Task<RefreshToken?> GetByHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default) =>
        dbContext.RefreshTokens
            .Include(token => token.User)
            .ThenInclude(user => user.Roles)
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

    public async Task RevokeAsync(
        string tokenHash,
        int userId,
        CancellationToken cancellationToken = default)
    {
        await dbContext.RefreshTokens
            .Where(token => token.TokenHash == tokenHash &&
                token.UserId == userId &&
                !token.IsRevoked)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(token => token.IsRevoked, true),
                cancellationToken);
    }
}
