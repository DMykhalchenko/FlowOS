// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.Privacy;

/// <summary>
/// Configuration for <see cref="R2PrivacyExportStore"/> — a <b>private</b> Cloudflare R2 bucket, bound
/// from <c>Privacy:Export:R2</c>. Credentials come from the environment or secret store, never the repo.
/// </summary>
/// <remarks>
/// A separate section, and in practice a separate bucket, from <c>Media:R2</c>. That is the point of the
/// separate port (#4539's storage ruling): an export expires and is collected, while media is durable, so
/// the two want different lifecycle rules on the bucket itself — and a dossier of personal data should not
/// share a namespace with avatars.
/// </remarks>
public sealed class R2PrivacyExportStoreOptions
{
    /// <summary>The S3-compatible R2 endpoint, e.g. <c>https://&lt;account&gt;.r2.cloudflarestorage.com</c>.</summary>
    public string ServiceUrl { get; set; } = string.Empty;

    public string BucketName { get; set; } = string.Empty;

    public string AccessKeyId { get; set; } = string.Empty;

    public string SecretAccessKey { get; set; } = string.Empty;
}
