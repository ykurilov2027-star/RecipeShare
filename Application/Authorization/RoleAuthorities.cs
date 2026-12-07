using RecipeShare.Models;

namespace RecipeShare.Application.Authorization;

public static class RoleAuthorities
{
    public static IReadOnlyList<Authority> ForRole(UserRole role) => role switch
    {
        UserRole.Member =>
        [
            Authority.FavoritesManageOwn,
            Authority.RecipesReadOwn
        ],
        UserRole.Author =>
        [
            Authority.RecipesCreate,
            Authority.RecipesUpdateOwn,
            Authority.RecipesCoverOwn
        ],
        UserRole.Admin =>
        [
            Authority.FavoritesManageOwn,
            Authority.RecipesReadOwn,
            Authority.RecipesCreate,
            Authority.RecipesUpdateOwn,
            Authority.RecipesCoverOwn,
            Authority.RecipesUpdateAny,
            Authority.RecipesCoverAny,
            Authority.RecipesDeleteAny,
            Authority.UsersRolesManage
        ],
        _ => []
    };
}
