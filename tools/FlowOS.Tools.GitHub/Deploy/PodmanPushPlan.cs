namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// The <c>podman push</c> invocations that publish a freshly built image's tags to GHCR — one push
/// per tag, all to the single <see cref="GhcrImage.Repository"/> package. Pure and testable: the
/// operation runs these; <c>--dry-run</c> prints them.
/// </summary>
public sealed record PodmanPushPlan(string Image, IReadOnlyList<string> Tags)
{
    public static PodmanPushPlan For(string image, ImageVersion version) => new(image, version.Tags);

    /// <summary>One <c>podman</c> argument vector per tag (excluding the leading <c>podman</c>).</summary>
    public IReadOnlyList<IReadOnlyList<string>> ToArgumentSets()
        => Tags.Select(t => (IReadOnlyList<string>)new[] { "push", $"{Image}:{t}" }).ToList();

    /// <summary>Human-readable, copy-pasteable push commands for dry-run output.</summary>
    public string ToCommandLines()
        => string.Join(System.Environment.NewLine, Tags.Select(t => $"podman push {Image}:{t}"));
}
