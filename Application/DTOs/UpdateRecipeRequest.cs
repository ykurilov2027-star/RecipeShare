using System.ComponentModel.DataAnnotations;
using RecipeShare.Application.Validation;

namespace RecipeShare.Application.DTOs;

/// <summary>Recipe data to replace an existing recipe.</summary>
public sealed record UpdateRecipeRequest
{
    /// <summary>Recipe title.</summary>
    [Required]
    [NotWhiteSpace]
    [MaxLength(200)]
    public required string Title { get; init; }

    /// <summary>Short recipe description.</summary>
    [Required]
    [NotWhiteSpace]
    [MaxLength(4000)]
    public required string Description { get; init; }

    /// <summary>Ingredients used in the recipe.</summary>
    [Required]
    [NotWhiteSpace]
    [MaxLength(4000)]
    public required string Ingredients { get; init; }

    /// <summary>Recipe preparation instructions.</summary>
    [Required]
    [NotWhiteSpace]
    [MaxLength(10000)]
    public required string Instructions { get; init; }

    /// <summary>Cooking time in minutes.</summary>
    [Range(1, 1440)]
    public int CookingTimeInMinutes { get; init; }

    /// <summary>ID of an existing recipe category.</summary>
    [Range(1, int.MaxValue)]
    public int CategoryId { get; init; }

    /// <summary>Optional address or location associated with the recipe.</summary>
    [MaxLength(500)]
    public string? Location { get; init; }
}
