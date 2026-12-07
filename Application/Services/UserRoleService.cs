using RecipeShare.Application.Authorization;
using RecipeShare.Application.Interfaces;
using RecipeShare.Domain.Exceptions;
using RecipeShare.Models;

namespace RecipeShare.Application.Services;

public sealed class UserRoleService(IUserRepository users)
{
    public async Task SetAuthorAsync(
        int userId,
        bool granted,
        CurrentActor actor,
        CancellationToken cancellationToken = default)
    {
        actor.Require(Authority.UsersRolesManage);
        if (await users.GetByIdAsync(userId, cancellationToken) is null)
        {
            throw new NotFoundException("The user does not exist.");
        }

        await users.SetRoleAsync(userId, UserRole.Author, granted, cancellationToken);
    }
}
