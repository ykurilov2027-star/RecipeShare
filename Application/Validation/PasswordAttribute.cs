using System.ComponentModel.DataAnnotations;

namespace RecipeShare.Application.Validation;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class PasswordAttribute : ValidationAttribute
{
    public PasswordAttribute()
        : base("Password must contain 8 to 72 characters, using only A-Z, a-z and 0-9, with at least one uppercase letter, one lowercase letter and one digit.")
    {
    }

    public override bool IsValid(object? value) =>
        value is null ||
        value is string password &&
        password.Length is >= 8 and <= 72 &&
        password.All(character =>
            character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9') &&
        password.Any(character => character is >= 'A' and <= 'Z') &&
        password.Any(character => character is >= 'a' and <= 'z') &&
        password.Any(character => character is >= '0' and <= '9');
}
