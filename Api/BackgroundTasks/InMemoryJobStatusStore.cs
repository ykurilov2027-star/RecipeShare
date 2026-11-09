using System.Collections.Concurrent;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Services;

namespace RecipeShare.Api.BackgroundTasks;

public sealed class InMemoryJobStatusStore : IJobStatusStore
{
    private readonly ConcurrentDictionary<Guid, BackgroundJobStatus> _statuses = new();

    public void SetStatus(Guid jobId, BackgroundJobStatus status) =>
        _statuses[jobId] = status;

    public BackgroundJobStatus? GetStatus(Guid jobId) =>
        _statuses.TryGetValue(jobId, out var status) ? status : null;
}
