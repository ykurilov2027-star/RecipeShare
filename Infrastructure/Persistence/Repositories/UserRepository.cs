using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RecipeShare.Application.Interfaces;
using RecipeShare.Data;
using RecipeShare.Domain.Exceptions;
using RecipeShare.Models;

namespace RecipeShare.Infrastructure.Persistence.Repositories;

public sealed class UserRepository(AppDbContext dbContext) : IUserRepository
{
    public Task<bool> IdentityExistsAsync(
        string normalizedUsername,
        string normalizedEmail,
        CancellationToken cancellationToken) =>
        dbContext.Users.AsNoTracking().AnyAsync(
            user => user.NormalizedUsername == normalizedUsername ||
                user.NormalizedEmail == normalizedEmail,
            cancellationToken);

    public async Task AddAsync(User user, CancellationToken cancellationToken)
    {
        dbContext.Users.Add(user);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            throw new ConflictException("That username or email is already registered.");
        }
    }

    public Task<User?> GetByNormalizedEmailAsync(
        string normalizedEmail,
        CancellationToken cancellationToken = default) =>
        dbContext.Users
            .AsNoTracking()
            .Include(user => user.Roles)
            .SingleOrDefaultAsync(
                user => user.NormalizedEmail == normalizedEmail,
                cancellationToken);

    public Task<User?> GetByNormalizedLoginAsync(
        string normalizedLogin,
        CancellationToken cancellationToken) =>
        dbContext.Users
            .AsNoTracking()
            .Include(user => user.Roles)
            .FirstOrDefaultAsync(
                user => user.NormalizedUsername == normalizedLogin ||
                    user.NormalizedEmail == normalizedLogin,
                cancellationToken);

    public Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        dbContext.Users
            .AsNoTracking()
            .Include(user => user.Roles)
            .FirstOrDefaultAsync(
                user => user.Id == id,
                cancellationToken);

    public async Task SetRoleAsync(
        int userId,
        UserRole role,
        bool granted,
        CancellationToken cancellationToken = default)
    {
        var roleName = role.ToString();
        if (granted)
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""INSERT INTO "UserRoles" ("UserId", "Role") VALUES ({userId}, {roleName}) ON CONFLICT DO NOTHING""",
                cancellationToken);
        }
        else
        {
            await dbContext.Set<UserRoleAssignment>()
                .Where(item => item.UserId == userId && item.Role == role)
                .ExecuteDeleteAsync(cancellationToken);
        }
    }

    public Task<User?> GetByExternalLoginAsync(
        string provider,
        string providerUserId,
        CancellationToken cancellationToken = default) =>
        dbContext.Users
            .AsNoTracking()
            .Include(user => user.Roles)
            .SingleOrDefaultAsync(
                user => user.ExternalLogins.Any(login =>
                    login.Provider == provider &&
                    login.ProviderUserId == providerUserId),
                cancellationToken);

    public async Task LinkExternalLoginAsync(
        int userId,
        string provider,
        string providerUserId,
        CancellationToken cancellationToken = default)
    {
        dbContext.ExternalLogins.Add(new ExternalLogin
        {
            UserId = userId,
            Provider = provider,
            ProviderUserId = providerUserId,
            CreatedAt = DateTimeOffset.UtcNow
        });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            throw new ConflictException("This external account is already linked.");
        }
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException exception)
    {
        if (exception.InnerException is SqliteException
            {
                SqliteErrorCode: 19,
                SqliteExtendedErrorCode: 2067
            })
        {
            return true;
        }

        var inner = exception.InnerException;
        if (inner is null)
        {
            return false;
        }

        var innerType = inner.GetType();
        var sqlState = innerType.GetProperty("SqlState")?.GetValue(inner) as string;
        var constraintName = innerType.GetProperty("ConstraintName")?.GetValue(inner) as string;

        return sqlState == "23505" &&
            constraintName is "IX_Users_NormalizedEmail" or "IX_Users_NormalizedUsername";
    }
}