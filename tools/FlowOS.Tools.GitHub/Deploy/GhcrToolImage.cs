namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// GHCR image for the <c>flowos-github</c> CLI tool itself.
/// The <c>latest</c> shifting tag is rebuilt and pushed after each merge to main via
/// <c>flowos-github tools image push</c>. Background CI test runs always pull the newest
/// image via <c>podman run --pull=newer</c>, so the tool is always fresh without manual
/// host-binary rebuilds.
/// </summary>
public static class GhcrToolImage
{
    public const string Repository = "ghcr.io/dmykhalchenko/flowos-github";
    public const string LatestTag  = "latest";
    public const string Latest     = $"{Repository}:{LatestTag}";

    public static string WithTag(string tag) => $"{Repository}:{tag}";
}
