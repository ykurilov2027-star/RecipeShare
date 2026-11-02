using System.ComponentModel.DataAnnotations;
using RecipeShare.Application.Validation;

namespace RecipeShare.Application.DTOs;

public sealed class RecipeQueryParameters : IValidatableObject
{
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 10;

    [NotWhiteSpace]
    [StringLength(200)]
    public string? Search { get; init; }

    [RegularExpression("(?i)^(title|categoryname|registrationcount|cookingtimeinminutes)$")]
    public string? SortBy { get; init; } = "title";

    [RegularExpression("(?i)^(asc|desc)$")]
    public string? Order { get; init; } = "asc";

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
