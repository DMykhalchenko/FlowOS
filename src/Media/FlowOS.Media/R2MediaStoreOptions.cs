// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Media;

/// <summary>
/// Configuration for <see cref="R2MediaStore"/> — the durable Cloudflare R2 target (ADR-0011 /
/// ADR-0008). Bound from the <c>Media:R2</c> section; credentials come from the environment /
/// secret store, never the repo. The bucket is <b>private</b> (served through-app, no public
/// or CDN origin), so no public-access settings live here.
/// </summary>
public sealed class R2MediaStoreOptions
{
    /// <summary>The S3-compatible R2 endpoint, e.g. <c>https://&lt;account&gt;.r2.cloudflarestorage.com</c>.</summary>
    public string ServiceUrl { get; set; } = string.Empty;

    public string BucketName { get; set; } = string.Empty;

    public string AccessKeyId { get; set; } = string.Empty;

    public string SecretAccessKey { get; set; } = string.Empty;
}
