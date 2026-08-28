// SPDX-License-Identifier: Apache-2.0
using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using FlowOS.Modules.Platform.Application.Privacy;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Privacy;

/// <summary>
/// Durable <see cref="IPrivacyExportStore"/> adapter backed by a <b>private</b> Cloudflare R2 bucket
/// (S3-compatible) — the mechanism ADR-0011 already established for media, reused behind this feature's
/// own port. Selected by <c>Privacy:Export:Store = r2</c>.
/// </summary>
/// <remarks>
/// The bucket is private and served through-app: the download endpoint checks the delivery link's
/// invariants in the aggregate before it ever asks this store for bytes, so no presigned URL, public ACL
/// or CDN origin exists for an export. The archive is stored under the opaque reference with no prefix
/// and no variant — an export has neither.
/// </remarks>
public sealed class R2PrivacyExportStore : IPrivacyExportStore
{
    private readonly IAmazonS3 _client;
    private readonly string _bucket;

    public R2PrivacyExportStore(IAmazonS3 client, IOptions<R2PrivacyExportStoreOptions> options)
    {
        _client = client;
        var bucket = options.Value.BucketName;
        if (string.IsNullOrWhiteSpace(bucket))
            throw new InvalidOperationException("privacy.export_r2_bucket_required");

        _bucket = bucket;
    }

    public async Task PutAsync(string reference, byte[] content, CancellationToken cancellationToken = default)
    {
        using var stream = new MemoryStream(content, writable: false);
        await _client.PutObjectAsync(
            new PutObjectRequest
            {
                BucketName = _bucket,
                Key = reference,
                InputStream = stream,
                ContentType = PrivacyExportArtifact.ContentType,
                // Workaround: Cloudflare R2 does not implement the SDK's default streaming payload
                // signature ("STREAMING-AWS4-HMAC-SHA256-PAYLOAD not implemented", #2800). Sign with
                // x-amz-content-sha256: UNSIGNED-PAYLOAD instead; integrity is covered by TLS.
                // Remove when R2 implements the streaming (aws-chunked) signature.
                DisablePayloadSigning = true,
            },
            cancellationToken);
    }

    public async Task<byte[]?> GetAsync(string reference, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _client.GetObjectAsync(_bucket, reference, cancellationToken);
            using var buffer = new MemoryStream();
            await response.ResponseStream.CopyToAsync(buffer, cancellationToken);
            return buffer.ToArray();
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound || ex.ErrorCode == "NoSuchKey")
        {
            // A missing archive is a null result (parity with the filesystem adapter); auth and every
            // other error still propagate rather than masquerading as "the export isn't there".
            return null;
        }
    }

    public async Task DeleteAsync(string reference, CancellationToken cancellationToken = default)
        => await _client.DeleteObjectAsync(_bucket, reference, cancellationToken);
}
