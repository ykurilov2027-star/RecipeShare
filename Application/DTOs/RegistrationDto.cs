using RecipeShare.Models;

namespace RecipeShare.Application.DTOs;

public sealed record RegistrationDto(
    int Id,
    int RecipeId,
    string AttendeeName,
    string AttendeeEmail,
    RegistrationStatus Status,
    DateTimeOffset RegisteredAt);
