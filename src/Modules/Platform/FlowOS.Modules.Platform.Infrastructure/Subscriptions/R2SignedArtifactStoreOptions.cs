// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

/// <summary>
/// Configuration for <see cref="R2SignedArtifactStore"/> — a <b>private</b> Cloudflare R2 bucket, bound
/// from <c>Signing:Artifacts:R2</c>. Credentials come from the environment or secret store, never the repo.
/// </summary>
/// <remarks>
/// Its own section and bucket, not <c>Media:R2</c> or <c>Privacy:Export:R2</c>: a signed artefact is durable
/// legal evidence that is never collected, so it wants no lifecycle expiry, and its credential should not
/// share a blast radius with avatars or with expiring personal-data dossiers.
/// </remarks>
public sealed class R2SignedArtifactStoreOptions
{
    /// <summary>The S3-compatible R2 endpoint, e.g. <c>https://&lt;account&gt;.r2.cloudflarestorage.com</c>.</summary>
    public string ServiceUrl { get; set; } = string.Empty;

    public string BucketName { get; set; } = string.Empty;

    public string AccessKeyId { get; set; } = string.Empty;

    public string SecretAccessKey { get; set; } = string.Empty;
}
