using System.ComponentModel.DataAnnotations;
using RecipeShare.Application.Validation;

namespace RecipeShare.Application.DTOs;

/// <summary>Filtering, sorting, and pagination options for recipe searches.</summary>
public sealed class RecipeQueryParameters : IValidatableObject
{
    /// <summary>One-based page number.</summary>
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    /// <summary>Number of recipes per page, from 1 to 100.</summary>
    [Range(1, 100)]
    public int PageSize { get; init; } = 10;

    /// <summary>Optional text matched against recipe title and description.</summary>
    [NotWhiteSpace]
    [StringLength(200)]
    public string? Search { get; init; }

    /// <summary>Sort key: title, categoryName, registrationCount, or cookingTimeInMinutes.</summary>
    [RegularExpression("(?i)^(title|categoryname|registrationcount|cookingtimeinminutes)$")]
    public string? SortBy { get; init; } = "title";

    /// <summary>Sort direction: asc or desc.</summary>
    [RegularExpression("(?i)^(asc|desc)$")]
    public string? Order { get; init; } = "asc";

    /// <summary>Optional category filter.</summary>
    [Range(1, int.MaxValue)]
    public int? CategoryId { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Page < 1 || PageSize < 1)
        {
            yield break;
        }

        if ((long)(Page - 1) * PageSize > int.MaxValue)
        {
            yield return new ValidationResult(
                "The requested page offset is too large.",
                [nameof(Page), nameof(PageSize)]);
        }
    }
}
