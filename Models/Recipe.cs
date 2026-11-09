namespace RecipeShare.Models;

public class Recipe
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Ingredients { get; set; } = string.Empty;

    public string Instructions { get; set; } = string.Empty;

    public int CookingTimeInMinutes { get; set; }

    public int CategoryId { get; set; }

    public int AuthorId { get; set; }

    public string? CoverImagePath { get; set; }

    public string? Location { get; set; }

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    public Category? Category { get; set; }

    public User? Author { get; set; }

    public ICollection<UserFavoriteRecipe> FavoritedBy { get; set; } =
        new List<UserFavoriteRecipe>();
}
