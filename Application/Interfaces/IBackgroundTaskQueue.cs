namespace RecipeShare.Application.Interfaces;

public interface IBackgroundTaskQueue
{
    ValueTask QueueAsync(
        Func<CancellationToken, Task> workItem,
        CancellationToken cancellationToken = default);

    ValueTask<Func<CancellationToken, Task>> DequeueAsync(
        CancellationToken cancellationToken);
}
