namespace RecipeShare.Models;

public class Registration
{
    public int Id { get; set; }

    public int RecipeId { get; set; }

    public string AttendeeName { get; set; } = string.Empty;

    public string AttendeeEmail { get; set; } = string.Empty;

    public RegistrationStatus Status { get; set; } = RegistrationStatus.Pending;

    public DateTimeOffset RegisteredAt { get; set; } = DateTimeOffset.UtcNow;

    public Recipe? Recipe { get; set; }
}
