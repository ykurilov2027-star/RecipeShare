using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using RecipeShare.Application.Options;

namespace RecipeShare.Application.Services;

public sealed class CoverImageUploadValidator(IOptions<FileStorageOptions> options)
{
    private const long BytesPerMegabyte = 1024L * 1024L;
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly byte[] JpegSignature = [0xff, 0xd8, 0xff];
    private readonly long _maxFileSizeBytes = (long)options.Value.MaxFileSizeMb * BytesPerMegabyte;

    public async Task ValidateAsync(IFormFile file, CancellationToken cancellationToken)
    {
        if (file.Length <= 0)
        {
            throw new ArgumentException("The uploaded image must not be empty.", nameof(file));
        }

        if (file.Length > _maxFileSizeBytes)
        {
            throw new ArgumentException(
                $"The uploaded image exceeds the {_maxFileSizeBytes / BytesPerMegabyte} MB size limit.",
                nameof(file));
        }

        var extension = Path.GetExtension(file.FileName);
        var expectedContentType = extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            _ => throw new ArgumentException(
                "Only .jpg, .jpeg, and .png images are allowed.",
                nameof(file))
        };

        if (!string.Equals(file.ContentType, expectedContentType, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "The image MIME type must match its file extension.",
                nameof(file));
        }

        var header = new byte[PngSignature.Length];
        await using var stream = file.OpenReadStream();
        var bytesRead = 0;
        while (bytesRead < header.Length)
        {
            var read = await stream.ReadAsync(header.AsMemory(bytesRead), cancellationToken);
            if (read == 0)
            {
                break;
            }

            bytesRead += read;
        }

        var hasValidSignature = expectedContentType switch
        {
            "image/png" => bytesRead == PngSignature.Length && header.SequenceEqual(PngSignature),
            "image/jpeg" => bytesRead >= JpegSignature.Length &&
                header.AsSpan(0, JpegSignature.Length).SequenceEqual(JpegSignature),
            _ => false
        };
        if (!hasValidSignature)
        {
            throw new ArgumentException("The file content is not a valid JPEG or PNG image.", nameof(file));
        }
    }
}
