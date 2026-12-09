namespace RecipeShare.Domain.Exceptions;

public sealed class InvalidCredentialsException(string message = "Invalid email or password.")
    : Exception(message);
