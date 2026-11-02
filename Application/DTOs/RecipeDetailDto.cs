namespace RecipeShare.Application.DTOs;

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
