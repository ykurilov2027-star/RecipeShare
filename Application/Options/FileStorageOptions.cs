namespace RecipeShare.Application.Options;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";

    public string UploadPath { get; set; } = "wwwroot/uploads";

    public int MaxFileSizeMb { get; set; } = 5;
}