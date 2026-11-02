using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Data;
using RecipeShare.Models;

namespace RecipeShare.Infrastructure.Persistence.Repositories;

public sealed class RecipeRepository(AppDbContext dbContext) : IRecipeRepository
{
    public async Task<PagedResult<RecipeDto>> GetPagedAsync(
        RecipeQueryParameters parameters,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Recipes
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            var search = parameters.Search.Trim();
            query = query.Where(recipe =>
                recipe.Title.Contains(search) || recipe.Description.Contains(search));
        }

        if (parameters.CategoryId is int categoryId)
        {
            query = query.Where(recipe => recipe.CategoryId == categoryId);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var descending = string.Equals(parameters.Order, "desc", StringComparison.OrdinalIgnoreCase);
        var orderedQuery = (parameters.SortBy?.ToLowerInvariant(), descending) switch
        {
            ("categoryname", false) => query.OrderBy(recipe => recipe.Category == null ? string.Empty : recipe.Category.Name).ThenBy(recipe => recipe.Id),
            ("categoryname", true) => query.OrderByDescending(recipe => recipe.Category == null ? string.Empty : recipe.Category.Name).ThenBy(recipe => recipe.Id),
            ("registrationcount", false) => query.OrderBy(recipe => recipe.Registrations.Count).ThenBy(recipe => recipe.Id),
            ("registrationcount", true) => query.OrderByDescending(recipe => recipe.Registrations.Count).ThenBy(recipe => recipe.Id),
            ("cookingtimeinminutes", false) => query.OrderBy(recipe => recipe.CookingTimeInMinutes).ThenBy(recipe => recipe.Id),
            ("cookingtimeinminutes", true) => query.OrderByDescending(recipe => recipe.CookingTimeInMinutes).ThenBy(recipe => recipe.Id),
            ("title", true) => query.OrderByDescending(recipe => recipe.Title).ThenBy(recipe => recipe.Id),
            _ => query.OrderBy(recipe => recipe.Title).ThenBy(recipe => recipe.Id)
        };

        var skip = (int)Math.Min((long)(parameters.Page - 1) * parameters.PageSize, int.MaxValue);
        var items = await orderedQuery
            .Select(recipe => new RecipeDto(
                recipe.Id,
                recipe.Title,
                recipe.Description,
                recipe.Ingredients,
                recipe.Instructions,
                recipe.CookingTimeInMinutes,
                recipe.CategoryId,
                recipe.Category == null ? string.Empty : recipe.Category.Name,
                recipe.Registrations.Count))
            .Skip(skip)
            .Take(parameters.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<RecipeDto>(items, parameters.Page, parameters.PageSize, totalCount);
    }

    public Task<RecipeDetailDto?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
        dbContext.Recipes
            .AsNoTracking()
            .Where(recipe => recipe.Id == id)
            .Select(recipe => new RecipeDetailDto(
                recipe.Id,
                recipe.Title,
                recipe.Description,
                recipe.Ingredients,
                recipe.Instructions,
                recipe.CookingTimeInMinutes,
                recipe.CategoryId,
                recipe.Category == null ? string.Empty : recipe.Category.Name,
                recipe.Registrations
                    .OrderBy(registration => registration.Id)
                    .Select(registration => new RegistrationDto(
                        registration.Id,
                        registration.RecipeId,
                        registration.AttendeeName,
                        registration.AttendeeEmail,
                        registration.Status,
                        registration.RegisteredAt))
                    .ToList()))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<RecipeDto?> AddRecipeAsync(
        CreateRecipeRequest request,
        CancellationToken cancellationToken)
    {
        var category = await dbContext.Categories
            .AsNoTracking()
            .FirstOrDefaultAsync(category => category.Id == request.CategoryId, cancellationToken);
        if (category is null)
        {
            return null;
        }

        var recipe = new Recipe
        {
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            Ingredients = request.Ingredients.Trim(),
            Instructions = request.Instructions.Trim(),
            CookingTimeInMinutes = request.CookingTimeInMinutes,
            CategoryId = request.CategoryId
        };

        dbContext.Recipes.Add(recipe);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new RecipeDto(
            recipe.Id,
            recipe.Title,
            recipe.Description,
            recipe.Ingredients,
            recipe.Instructions,
            recipe.CookingTimeInMinutes,
            recipe.CategoryId,
            category.Name,
            0);
    }

    public async Task<IReadOnlyList<RegistrationDto>?> GetRegistrationsAsync(
        int recipeId,
        CancellationToken cancellationToken)
    {
        var recipeExists = await dbContext.Recipes
            .AsNoTracking()
            .AnyAsync(recipe => recipe.Id == recipeId, cancellationToken);

        if (!recipeExists)
        {
            return null;
        }

        return await dbContext.Registrations
            .AsNoTracking()
            .Where(registration => registration.RecipeId == recipeId)
            .OrderBy(registration => registration.Id)
            .Select(registration => new RegistrationDto(
                registration.Id,
                registration.RecipeId,
                registration.AttendeeName,
                registration.AttendeeEmail,
                registration.Status,
                registration.RegisteredAt))
            .ToListAsync(cancellationToken);
    }

    public Task<RegistrationDto?> GetRegistrationByIdAsync(
        int recipeId,
        int registrationId,
        CancellationToken cancellationToken) =>
        dbContext.Registrations
            .AsNoTracking()
            .Where(registration =>
                registration.RecipeId == recipeId && registration.Id == registrationId)
            .Select(registration => new RegistrationDto(
                registration.Id,
                registration.RecipeId,
                registration.AttendeeName,
                registration.AttendeeEmail,
                registration.Status,
                registration.RegisteredAt))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<RegistrationDto?> AddRegistrationAsync(
        int recipeId,
        CreateRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        var recipeExists = await dbContext.Recipes
            .AsNoTracking()
            .AnyAsync(recipe => recipe.Id == recipeId, cancellationToken);

        if (!recipeExists)
        {
            return null;
        }

        var registration = new Registration
        {
            RecipeId = recipeId,
            AttendeeName = request.AttendeeName.Trim(),
            AttendeeEmail = request.AttendeeEmail.Trim().ToLowerInvariant(),
            Status = RegistrationStatus.Pending,
            RegisteredAt = DateTimeOffset.UtcNow
        };

        dbContext.Registrations.Add(registration);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqliteException
            {
                SqliteErrorCode: 19,
                SqliteExtendedErrorCode: 2067
            })
        {
            throw new RecipeShare.Domain.Exceptions.ConflictException(
                "This email is already registered for the recipe.");
        }

        return new RegistrationDto(
            registration.Id,
            registration.RecipeId,
            registration.AttendeeName,
            registration.AttendeeEmail,
            registration.Status,
            registration.RegisteredAt);
    }

    public Task<bool> RegistrationExistsAsync(
        int recipeId,
        string attendeeEmail,
        CancellationToken cancellationToken) =>
        dbContext.Registrations
            .AsNoTracking()
            .AnyAsync(
                registration => registration.RecipeId == recipeId &&
                    registration.AttendeeEmail == attendeeEmail,
                cancellationToken);
}
