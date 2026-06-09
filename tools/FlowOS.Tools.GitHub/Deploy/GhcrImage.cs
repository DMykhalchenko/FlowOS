namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// The single GHCR package the deploy pipeline builds, pushes, and pulls. One repository serves
/// every environment — staging and production differ by tag or digest only (ADR-0008 §3,
/// promotion-by-digest), never by a per-environment or per-module image. The namespace mirrors the
/// repository owner in <c>scripts/github/flowos-github.config.json</c>, lowercased as GHCR requires.
/// </summary>
public static class GhcrImage
{
    public const string Repository = "ghcr.io/dmykhalchenko/flowos-web";

    /// <summary>Image reference for a tag, e.g. <c>ghcr.io/dmykhalchenko/flowos-web:latest</c>.</summary>
    public static string WithTag(string tag) => $"{Repository}:{tag}";

    /// <summary>Image reference for a digest, e.g. <c>ghcr.io/dmykhalchenko/flowos-web@sha256:…</c>.</summary>
    public static string WithDigest(string digest) => $"{Repository}@{digest}";
}
