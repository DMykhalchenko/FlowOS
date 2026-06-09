namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// The concrete <c>podman build</c> invocation for an image version: tags, OCI labels, and the
/// version build-arg. Pure and testable — the timestamp is injected, never read from the clock here.
/// </summary>
public sealed record PodmanBuildPlan(
    string Image,
    ImageVersion Version,
    string CreatedUtcIso,
    string Containerfile,
    string Context)
{
    public static PodmanBuildPlan Create(
        string image, ImageVersion version, DateTimeOffset createdUtc, string containerfile, string context)
        => new(image, version, createdUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ"), containerfile, context);

    /// <summary>The full <c>podman</c> argument vector (excluding the leading <c>podman</c> executable).</summary>
    public IReadOnlyList<string> ToArguments()
    {
        var args = new List<string> { "build", "-f", Containerfile };

        foreach (var tag in Version.Tags)
        {
            args.Add("-t");
            args.Add($"{Image}:{tag}");
        }

        args.Add("--build-arg");
        args.Add($"VERSION={Version.SemVer}");
        args.Add("--label");
        args.Add($"org.opencontainers.image.version={Version.SemVer}");
        args.Add("--label");
        args.Add($"org.opencontainers.image.revision={Version.ShortSha}");
        args.Add("--label");
        args.Add($"org.opencontainers.image.created={CreatedUtcIso}");
        args.Add(Context);

        return args;
    }

    /// <summary>Human-readable, copy-pasteable command line for dry-run output.</summary>
    public string ToCommandLine()
        => "podman " + string.Join(' ', ToArguments().Select(Quote));

    private static string Quote(string arg) => arg.Contains(' ', StringComparison.Ordinal) ? $"\"{arg}\"" : arg;
}
