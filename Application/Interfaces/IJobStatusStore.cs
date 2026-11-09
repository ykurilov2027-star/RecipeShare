using RecipeShare.Application.Services;

namespace RecipeShare.Application.Interfaces;

public interface IJobStatusStore
{
    void SetStatus(Guid jobId, BackgroundJobStatus status);

    BackgroundJobStatus? GetStatus(Guid jobId);
}
