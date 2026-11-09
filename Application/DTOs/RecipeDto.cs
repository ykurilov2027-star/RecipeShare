namespace RecipeShare.Application.DTOs;

/// <summary>Recipe summary returned by recipe search and creation operations.</summary>
/// <param name="Id">Recipe identifier.</param>
/// <param name="Title">Recipe title.</param>
/// <param name="Description">Recipe description.</param>
/// <param name="Ingredients">Recipe ingredients.</param>
/// <param name="Instructions">Recipe preparation instructions.</param>
/// <param name="CookingTimeInMinutes">Cooking time in minutes.</param>
/// <param name="CategoryId">Category identifier.</param>
/// <param name="CategoryName">Category name.</param>
/// <param name="AuthorUsername">Username of the recipe author.</param>
/// <param name="FavoriteCount">Number of users who favorited this recipe.</param>
/// <param name="IsFavorite">Whether the current user favorited this recipe.</param>
/// <param name="Location">Optional location associated with the recipe.</param>
/// <param name="Latitude">Geocoded latitude, when available.</param>
/// <param name="Longitude">Geocoded longitude, when available.</param>
public sealed record RecipeDto(
    int Id,
    string Title,
    string Description,
    string Ingredients,
    string Instructions,
    int CookingTimeInMinutes,
    int CategoryId,
    string CategoryName,
    string AuthorUsername,
    int FavoriteCount,
    bool IsFavorite,
    string? Location,
    double? Latitude,
    double? Longitude);
