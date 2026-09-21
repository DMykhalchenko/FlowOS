// SPDX-License-Identifier: Apache-2.0
using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using FlowOS.Modules.Platform.Application.Subscriptions;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

/// <summary>
/// Durable <see cref="ISignedArtifactStore"/> adapter backed by a <b>private</b> Cloudflare R2 bucket
/// (#5363). Selected by <c>Signing:Artifacts:Store = r2</c>. The object key is the reference plus the same
/// <c>.p7s</c> extension the filesystem adapter uses, so a reference resolves to the same logical name in
/// either backing store.
/// </summary>
public sealed class R2SignedArtifactStore : ISignedArtifactStore
{
    private const string ArtifactExtension = ".p7s";
    private const string ArtifactContentType = "application/pkcs7-signature";

    private readonly IAmazonS3 _client;
    private readonly string _bucket;

    public R2SignedArtifactStore(IAmazonS3 client, IOptions<R2SignedArtifactStoreOptions> options)
    {
        _client = client;
        var bucket = options.Value.BucketName;
        if (string.IsNullOrWhiteSpace(bucket))
            throw new InvalidOperationException("platform.signing.artifact_r2_bucket_required");

        _bucket = bucket;
    }

    public async Task PutAsync(string reference, byte[] content, CancellationToken cancellationToken = default)
    {
        using var stream = new MemoryStream(content, writable: false);
        await _client.PutObjectAsync(
            new PutObjectRequest
            {
                BucketName = _bucket,
                Key = ResolveKey(reference),
                InputStream = stream,
                ContentType = ArtifactContentType,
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
            using var response = await _client.GetObjectAsync(_bucket, ResolveKey(reference), cancellationToken);
            using var buffer = new MemoryStream();
            await response.ResponseStream.CopyToAsync(buffer, cancellationToken);
            return buffer.ToArray();
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound || ex.ErrorCode == "NoSuchKey")
        {
            // A missing artefact is a null result (parity with the filesystem adapter); auth and every
            // other error still propagate rather than masquerading as "the artefact isn't there".
            return null;
        }
    }

    private static string ResolveKey(string reference)
    {
        if (string.IsNullOrWhiteSpace(reference) || reference.Contains("..", StringComparison.Ordinal))
            throw new InvalidOperationException("platform.signing.invalid_artifact_reference");

        return reference + ArtifactExtension;
    }
}
