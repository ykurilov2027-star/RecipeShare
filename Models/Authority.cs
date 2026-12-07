namespace RecipeShare.Models;

public enum Authority
{
    FavoritesManageOwn,
    RecipesReadOwn,
    RecipesCreate,
    RecipesUpdateOwn,
    RecipesCoverOwn,
    RecipesUpdateAny,
    RecipesCoverAny,
    RecipesDeleteAny,
    UsersRolesManage
}
