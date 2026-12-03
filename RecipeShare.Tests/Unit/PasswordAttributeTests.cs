using RecipeShare.Application.Validation;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class PasswordAttributeTests
{
    private readonly PasswordAttribute _attribute = new();

    [Theory]
    [InlineData(null)]
    [InlineData("Recipe12")]
    [InlineData("Aa1aaaaa")]
    public void IsValid_WhenPasswordMeetsPolicy_ReturnsTrue(string? password)
    {
        Assert.True(_attribute.IsValid(password));
    }

    [Fact]
    public void IsValid_WhenPasswordLengthIs72_ReturnsTrue_And73ReturnsFalse()
    {
        var maxValid = "Aa1" + new string('a', 69);
        var tooLong = "Aa1" + new string('a', 70);

        Assert.Equal(72, maxValid.Length);
        Assert.True(_attribute.IsValid(maxValid));
        Assert.False(_attribute.IsValid(tooLong));
    }

    [Theory]
    [InlineData("Aa1aaaa")]
    [InlineData("recipeshare1")]
    [InlineData("RECIPESHARE1")]
    [InlineData("RecipeShare")]
    [InlineData("Recipe12!")]
    [InlineData("РецептAb12")]
    [InlineData("Recipe 12")]
    [InlineData("")]
    public void IsValid_WhenPasswordViolatesPolicy_ReturnsFalse(string password)
    {
        Assert.False(_attribute.IsValid(password));
    }
}
