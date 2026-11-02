using System.ComponentModel.DataAnnotations;
using RecipeShare.Application.Validation;

namespace RecipeShare.Application.DTOs;

/// <summary>Data required to register an attendee for a recipe.</summary>
public sealed record CreateRegistrationRequest
{
    /// <summary>Attendee's full name.</summary>
    [Required]
    [NotWhiteSpace]
    [MaxLength(200)]
    public required string AttendeeName { get; init; }

    /// <summary>Attendee's email address.</summary>
    [Required]
    [NotWhiteSpace]
    [EmailAddress]
    [MaxLength(320)]
    public required string AttendeeEmail { get; init; }
}
