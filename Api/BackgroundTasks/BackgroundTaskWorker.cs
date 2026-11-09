using RecipeShare.Application.Interfaces;

namespace RecipeShare.Api.BackgroundTasks;

public sealed class BackgroundTaskWorker(
    IBackgroundTaskQueue taskQueue,
    ILogger<BackgroundTaskWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            Func<CancellationToken, Task> workItem;
            try
            {
                workItem = await taskQueue.DequeueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await workItem(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException exception)
            {
                logger.LogWarning(exception, "A background task was cancelled.");
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "A background task failed.");
            }
        }
    }
}
