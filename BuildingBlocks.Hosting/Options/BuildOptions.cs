namespace BuildingBlocks.Hosting.Options;

/// <summary>
/// Describes the build of the running application. Set by the Docker build; empty for local runs.
/// </summary>
public sealed class BuildOptions
{
    public const string SectionName = "Build";

    public string? Version { get; set; }

    public string? Sha { get; set; }

    public DateTimeOffset? BuiltAt { get; set; }
}
