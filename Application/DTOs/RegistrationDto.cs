using RecipeShare.Models;

namespace RecipeShare.Application.DTOs;

/// <summary>Registration details returned by the API.</summary>
/// <param name="Id">Registration identifier.</param>
/// <param name="RecipeId">Associated recipe identifier.</param>
/// <param name="AttendeeName">Attendee's full name.</param>
/// <param name="AttendeeEmail">Attendee's email address.</param>
/// <param name="Status">Current registration status.</param>
/// <param name="RegisteredAt">Registration timestamp.</param>
public sealed record RegistrationDto(
    int Id,
    int RecipeId,
    string AttendeeName,
    string AttendeeEmail,
    RegistrationStatus Status,
    DateTimeOffset RegisteredAt);
