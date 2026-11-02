namespace RecipeShare.Application.DTOs;

/// <summary>Recipe details including its registrations.</summary>
/// <param name="Id">Recipe identifier.</param>
/// <param name="Title">Recipe title.</param>
/// <param name="Description">Recipe description.</param>
/// <param name="Ingredients">Recipe ingredients.</param>
/// <param name="Instructions">Recipe preparation instructions.</param>
/// <param name="CookingTimeInMinutes">Cooking time in minutes.</param>
/// <param name="CategoryId">Category identifier.</param>
/// <param name="CategoryName">Category name.</param>
/// <param name="Registrations">Registrations associated with the recipe.</param>
public sealed record RecipeDetailDto(
    int Id,
    string Title,
    string Description,
    string Ingredients,
    string Instructions,
    int CookingTimeInMinutes,
    int CategoryId,
    string CategoryName,
    IReadOnlyList<RegistrationDto> Registrations);
