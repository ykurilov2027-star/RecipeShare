namespace RecipeShare.Domain.Exceptions;

public sealed class InvalidRefreshTokenException()
    : Exception("Invalid or expired refresh token.");
