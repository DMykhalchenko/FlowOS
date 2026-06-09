namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// A resolved image version: the semantic version string plus the ordered list of image tag
/// suffixes to apply (e.g. <c>1.4.0</c>, <c>sha-9f3a1c</c>, <c>latest</c>).
/// </summary>
public sealed record ImageVersion(
    string SemVer,
    string ShortSha,
    bool IsRelease,
    IReadOnlyList<string> Tags);
