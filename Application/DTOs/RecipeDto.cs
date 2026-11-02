namespace RecipeShare.Application.DTOs;

public sealed record RecipeDto(
    int Id,
    string Title,
    string Description,
    string Ingredients,
    string Instructions,
    int CookingTimeInMinutes,
    int CategoryId,
    string CategoryName,
    int RegistrationCount);
