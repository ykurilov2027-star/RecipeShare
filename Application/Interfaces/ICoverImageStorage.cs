using Microsoft.AspNetCore.Http;

namespace RecipeShare.Application.Interfaces;

public interface ICoverImageStorage
{
    Task<string> SaveAsync(IFormFile file, CancellationToken cancellationToken);

    Task DeleteAsync(string? storedPath, CancellationToken cancellationToken);

    StoredCoverImage? OpenRead(string storedPath);
}

public sealed record StoredCoverImage(FileStream Stream, string ContentType);
