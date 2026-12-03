namespace RecipeShare.Models;

public sealed class UserRoleAssignment
{
    public int UserId { get; set; }

    public UserRole Role { get; set; }
}
