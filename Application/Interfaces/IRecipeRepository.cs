using RecipeShare.Application.DTOs;

namespace RecipeShare.Application.Interfaces;

public interface IRecipeRepository
{
    Task<PagedResult<RecipeDto>> GetPagedAsync(
        RecipeQueryParameters parameters,
        CancellationToken cancellationToken);

    Task<RecipeDetailDto?> GetByIdAsync(int id, CancellationToken cancellationToken);

    Task<RecipeDto?> AddRecipeAsync(
        CreateRecipeRequest request,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<RegistrationDto>?> GetRegistrationsAsync(
        int recipeId,
        CancellationToken cancellationToken);

    Task<RegistrationDto?> GetRegistrationByIdAsync(
        int recipeId,
        int registrationId,
        CancellationToken cancellationToken);

    Task<RegistrationDto?> AddRegistrationAsync(
        int recipeId,
        CreateRegistrationRequest request,
        CancellationToken cancellationToken);

    Task<bool> RegistrationExistsAsync(
        int recipeId,
        string attendeeEmail,
        CancellationToken cancellationToken);
}
