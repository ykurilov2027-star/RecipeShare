using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Domain.Exceptions;
using EmailAddressAttribute = System.ComponentModel.DataAnnotations.EmailAddressAttribute;

namespace RecipeShare.Application.Services;

public sealed class RecipeService(IRecipeRepository recipeRepository)
{
    public Task<PagedResult<RecipeDto>> GetPagedAsync(
        RecipeQueryParameters parameters,
        CancellationToken cancellationToken) =>
        recipeRepository.GetPagedAsync(parameters, cancellationToken);

    public async Task<RecipeDetailDto> GetByIdAsync(int id, CancellationToken cancellationToken) =>
        await recipeRepository.GetByIdAsync(id, cancellationToken)
        ?? throw new NotFoundException($"Recipe {id} was not found.");

    public async Task<RecipeDto> CreateRecipeAsync(
        CreateRecipeRequest request,
        CancellationToken cancellationToken)
    {
        ValidateRecipeRequest(request);
        return await recipeRepository.AddRecipeAsync(request, cancellationToken)
            ?? throw new NotFoundException($"Category {request.CategoryId} was not found.");
    }

    public async Task<IReadOnlyList<RegistrationDto>> GetRegistrationsAsync(
        int recipeId,
        CancellationToken cancellationToken) =>
        await recipeRepository.GetRegistrationsAsync(recipeId, cancellationToken)
        ?? throw new NotFoundException($"Recipe {recipeId} was not found.");

    public async Task<RegistrationDto> GetRegistrationByIdAsync(
        int recipeId,
        int registrationId,
        CancellationToken cancellationToken) =>
        await recipeRepository.GetRegistrationByIdAsync(recipeId, registrationId, cancellationToken)
        ?? throw new NotFoundException($"Registration {registrationId} was not found for recipe {recipeId}.");

    public async Task<RegistrationDto> AddRegistrationAsync(
        int recipeId,
        CreateRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        ValidateRegistrationRequest(request);

        var email = request.AttendeeEmail.Trim().ToLowerInvariant();
        if (await recipeRepository.RegistrationExistsAsync(recipeId, email, cancellationToken))
        {
            throw new ConflictException("This email is already registered for the recipe.");
        }

        return await recipeRepository.AddRegistrationAsync(recipeId, request, cancellationToken)
            ?? throw new NotFoundException($"Recipe {recipeId} was not found.");
    }

    private static void ValidateRecipeRequest(CreateRecipeRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        AddRequiredError(errors, nameof(request.Title), request.Title);
        AddRequiredError(errors, nameof(request.Description), request.Description);
        AddRequiredError(errors, nameof(request.Ingredients), request.Ingredients);
        AddRequiredError(errors, nameof(request.Instructions), request.Instructions);

        if (request.CookingTimeInMinutes is < 1 or > 1440)
        {
            errors[nameof(request.CookingTimeInMinutes)] = ["Cooking time must be between 1 and 1440 minutes."];
        }

        if (request.CategoryId < 1)
        {
            errors[nameof(request.CategoryId)] = ["Category ID must be positive."];
        }

        ThrowIfInvalid(errors);
    }

    private static void ValidateRegistrationRequest(CreateRegistrationRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        AddRequiredError(errors, nameof(request.AttendeeName), request.AttendeeName);
        AddRequiredError(errors, nameof(request.AttendeeEmail), request.AttendeeEmail);

        if (!string.IsNullOrWhiteSpace(request.AttendeeEmail) &&
            !new EmailAddressAttribute().IsValid(request.AttendeeEmail))
        {
            errors[nameof(request.AttendeeEmail)] = ["A valid email address is required."];
        }

        ThrowIfInvalid(errors);
    }

    private static void AddRequiredError(
        IDictionary<string, string[]> errors,
        string field,
        string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors[field] = [$"{field} must not be blank."];
        }
    }

    private static void ThrowIfInvalid(Dictionary<string, string[]> errors)
    {
        if (errors.Count > 0)
        {
            throw new ValidationException("One or more domain validation errors occurred.", errors);
        }
    }
}
