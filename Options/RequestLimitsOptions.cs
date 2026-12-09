namespace RecipeShare.Options;

public sealed class RequestLimitsOptions
{
    public const string SectionName = "RequestLimits";

    public long MaxJsonBodyBytes { get; set; } = 1_048_576;
}
