using System.ComponentModel.DataAnnotations;
using RecipeShare.Application.Validation;

namespace RecipeShare.Application.DTOs;

public sealed record CreateRegistrationRequest
{
    [Required]
    [NotWhiteSpace]
    [StringLength(200, MinimumLength = 1)]
    public required string AttendeeName { get; init; }

    [Required]
    [NotWhiteSpace]
    [EmailAddress]
    [StringLength(320)]
    public required string AttendeeEmail { get; init; }
}
