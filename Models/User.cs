namespace RecipeShare.Models;

public class User
{
    public int Id { get; set; }

    public string Username { get; set; } = string.Empty;

    public string NormalizedUsername { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string NormalizedEmail { get; set; } = string.Empty;

    public string? DisplayName { get; set; }

    public string PasswordHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<UserRoleAssignment> Roles { get; set; } =
        new List<UserRoleAssignment>();

    public ICollection<ExternalLogin> ExternalLogins { get; set; } =
        new List<ExternalLogin>();

    public ICollection<Recipe> Recipes { get; set; } = new List<Recipe>();

    public ICollection<UserFavoriteRecipe> FavoriteRecipes { get; set; } =
        new List<UserFavoriteRecipe>();
}