using System.Text.RegularExpressions;

namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// Derives the image version and tag set from git facts. Pure — no git invocation, no clock.
///
/// Scheme (ADR-0008): an exact, clean semver tag yields a release
/// (<c>X.Y.Z</c> + <c>sha-&lt;short&gt;</c> + <c>latest</c>); anything else is a pre-release
/// build (<c>&lt;base&gt;-dev[.&lt;ahead&gt;]+&lt;sha&gt;[.dirty]</c>) tagged <c>sha-&lt;short&gt;</c>
/// + <c>dev</c>, so <c>latest</c> only ever points at a real release.
/// </summary>
public static partial class GitVersionResolver
{
    public static ImageVersion Resolve(GitVersionInputs inputs)
    {
        if (string.IsNullOrWhiteSpace(inputs.ShortSha))
            throw new InvalidOperationException("deploy.short_sha_required");

        var sha = inputs.ShortSha.Trim();
        var shaTag = $"sha-{sha}";

        var exact = NormalizeSemver(inputs.ExactTag);
        if (exact is not null && !inputs.Dirty)
            return new ImageVersion(exact, sha, IsRelease: true, [exact, shaTag, "latest"]);

        var baseVersion = NormalizeSemver(inputs.LatestTag) ?? "0.0.0";
        var ahead = inputs.CommitsSinceTag is > 0 ? $".{inputs.CommitsSinceTag}" : string.Empty;
        var dirty = inputs.Dirty ? ".dirty" : string.Empty;
        var semver = $"{baseVersion}-dev{ahead}+{sha}{dirty}";

        return new ImageVersion(semver, sha, IsRelease: false, [shaTag, "dev"]);
    }

    /// <summary>
    /// True when <paramref name="tag"/> is a clean release tag (<c>vX.Y.Z</c>, no pre-release suffix) —
    /// the same test that promotes a tag to a release. Lets callers pick the clean tag when several tags
    /// (e.g. a clean <c>v0.5.0</c> and a descriptive <c>v0.5.0-practitioner-platform</c>) share a commit.
    /// </summary>
    public static bool IsReleaseTag(string? tag) => NormalizeSemver(tag) is not null;

    /// <summary>Returns the bare <c>X.Y.Z</c> form of a tag (stripping a leading v), or null if not semver.</summary>
    private static string? NormalizeSemver(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return null;

        var trimmed = tag.Trim().TrimStart('v', 'V');
        return SemverPattern().IsMatch(trimmed) ? trimmed : null;
    }

    [GeneratedRegex(@"^\d+\.\d+\.\d+$")]
    private static partial Regex SemverPattern();
}
