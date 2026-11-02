using System.ComponentModel.DataAnnotations;
using RecipeShare.Application.Validation;

namespace RecipeShare.Application.DTOs;

public sealed record CreateRecipeRequest
{
    [Required]
    [NotWhiteSpace]
    [StringLength(200)]
    public required string Title { get; init; }

    [Required]
    [NotWhiteSpace]
    [StringLength(4000)]
    public required string Description { get; init; }

    [Required]
    [NotWhiteSpace]
    [StringLength(4000)]
    public required string Ingredients { get; init; }

    [Required]
    [NotWhiteSpace]
    [StringLength(10000)]
    public required string Instructions { get; init; }

    [Range(1, 1440)]
    public int CookingTimeInMinutes { get; init; }

    [Range(1, int.MaxValue)]
    public int CategoryId { get; init; }
}
