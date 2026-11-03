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

    public Task<User?> GetByNormalizedLoginAsync(
        string normalizedLogin,
        CancellationToken cancellationToken) =>
        dbContext.Users.AsNoTracking().FirstOrDefaultAsync(
            user => user.NormalizedUsername == normalizedLogin ||
                user.NormalizedEmail == normalizedLogin,
            cancellationToken);

    public Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
        dbContext.Users.AsNoTracking().FirstOrDefaultAsync(
            user => user.Id == id,
            cancellationToken);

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

        return exception.InnerException?.GetType()
            .GetProperty("SqlState")?
            .GetValue(exception.InnerException) is string { } sqlState && sqlState == "23505";
    }
}