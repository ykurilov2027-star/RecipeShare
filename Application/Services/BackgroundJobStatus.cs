namespace RecipeShare.Application.Services;

public enum BackgroundJobStatus
{
    Pending,
    Processing,
    Done,
    Failed,
    Cancelled
}
