using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Options;

namespace RecipeShare.Infrastructure.Storage;

public sealed class LocalCoverImageStorage : ICoverImageStorage
{
    private readonly string _uploadRoot;

    public LocalCoverImageStorage(
        IOptions<FileStorageOptions> options,
        IWebHostEnvironment environment)
    {
        _uploadRoot = Path.GetFullPath(options.Value.UploadPath, environment.ContentRootPath);
    }

    public async Task<string> SaveAsync(IFormFile file, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".jpg" or ".jpeg" or ".png"))
        {
            throw new ArgumentException("Only .jpg, .jpeg, and .png images are allowed.", nameof(file));
        }

        Directory.CreateDirectory(_uploadRoot);
        var storedPath = $"{Guid.NewGuid():N}{extension}";
        var fullPath = GetContainedPath(storedPath);
        var fileCreated = false;

        try
        {
            await using var destination = new FileStream(
                fullPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            fileCreated = true;
            await file.CopyToAsync(destination, cancellationToken);
        }
        catch (Exception saveException)
        {
            if (!fileCreated)
            {
                throw;
            }

            try
            {
                File.Delete(fullPath);
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException(
                    "Saving the cover image failed and its partial file could not be removed.",
                    saveException,
                    cleanupException);
            }

            throw;
        }

        return storedPath;
    }

    public Task DeleteAsync(string? storedPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (storedPath is not null)
        {
            var fullPath = GetContainedPath(storedPath);
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    public StoredCoverImage? OpenRead(string storedPath)
    {
        var fullPath = GetContainedPath(storedPath);
        if (!File.Exists(fullPath))
        {
            return null;
        }

        var contentType = Path.GetExtension(storedPath).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            _ => throw new InvalidDataException("The stored cover image has an unsupported extension.")
        };

        return new StoredCoverImage(
            new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read),
            contentType);
    }

    private string GetContainedPath(string storedPath)
    {
        if (string.IsNullOrWhiteSpace(storedPath) ||
            !string.Equals(Path.GetFileName(storedPath), storedPath, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The stored cover image path is invalid.");
        }

        var fullPath = Path.GetFullPath(Path.Combine(_uploadRoot, storedPath));
        var rootWithSeparator = _uploadRoot.EndsWith(Path.DirectorySeparatorChar)
            ? _uploadRoot
            : _uploadRoot + Path.DirectorySeparatorChar;

        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The stored cover image path is outside the upload directory.");
        }

        return fullPath;
    }
}
