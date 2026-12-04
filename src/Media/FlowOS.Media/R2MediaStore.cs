// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Runtime.CompilerServices;
using Amazon.S3;
using Amazon.S3.Model;
using FlowOS.BuildingBlocks.Domain.Media;
using Microsoft.Extensions.Options;

namespace FlowOS.Media;

/// <summary>
/// Durable <see cref="IMediaStore"/> adapter backed by a <b>private</b> Cloudflare R2 bucket
/// (S3-compatible) — the production target behind the same port as
/// <see cref="FilesystemMediaStore"/> (ADR-0011). Renditions are stored under
/// <c>{key}/{variant}</c>; the bucket is private and served through-app, so no public ACL or CDN
/// origin is set. Activated by <c>Media:Store = r2</c>; until the bucket is provisioned the
/// filesystem adapter remains the dev/interim path.
/// </summary>
public sealed class R2MediaStore : IMediaStore
{
    private readonly IAmazonS3 _client;
    private readonly string _bucket;

    public R2MediaStore(IAmazonS3 client, IOptions<R2MediaStoreOptions> options)
    {
        _client = client;
        var bucket = options.Value.BucketName;
        if (string.IsNullOrWhiteSpace(bucket))
            throw new InvalidOperationException("media.r2_bucket_required");

        _bucket = bucket;
    }

    public async Task PutAsync(MediaRef reference, MediaVariant variant, MediaContent content, CancellationToken cancellationToken = default)
    {
        using var stream = new MemoryStream(content.Bytes, writable: false);
        await _client.PutObjectAsync(
            new PutObjectRequest
            {
                BucketName = _bucket,
                Key = ObjectKey(reference, variant),
                InputStream = stream,
                ContentType = content.ContentType,
                // Workaround: Cloudflare R2 rejects the SDK's default streaming payload signature
                // ("STREAMING-AWS4-HMAC-SHA256-PAYLOAD not implemented", #2800) — a second R2/AWS-SDK
                // incompatibility beyond the checksum trailer #2751 already disabled. Sign with
                // x-amz-content-sha256: UNSIGNED-PAYLOAD instead; integrity is covered by TLS.
                // Remove when R2 implements the streaming (aws-chunked) signature.
                DisablePayloadSigning = true,
            },
            cancellationToken);
    }

    public async Task<MediaContent?> GetAsync(MediaRef reference, MediaVariant variant, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _client.GetObjectAsync(_bucket, ObjectKey(reference, variant), cancellationToken);
            using var buffer = new MemoryStream();
            await response.ResponseStream.CopyToAsync(buffer, cancellationToken);
            return new MediaContent(buffer.ToArray(), response.Headers.ContentType ?? "application/octet-stream");
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound || ex.ErrorCode == "NoSuchKey")
        {
            // A missing object is a null result (parity with FilesystemMediaStore); auth/other
            // errors still propagate rather than masquerading as "not found".
            return null;
        }
    }

    public async Task DeleteAsync(MediaRef reference, CancellationToken cancellationToken = default)
    {
        // Variants are a bounded set, so delete every possible rendition key in one batch;
        // deleting an absent key is a no-op, keeping this idempotent.
        var objects = Enum.GetValues<MediaVariant>()
            .Select(variant => new KeyVersion { Key = ObjectKey(reference, variant) })
            .ToList();

        await _client.DeleteObjectsAsync(new DeleteObjectsRequest { BucketName = _bucket, Objects = objects }, cancellationToken);
    }

    public async IAsyncEnumerable<StoredMediaAsset> ListAsync(
        string keyPrefix, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // Objects are {key}/{variant}, and a listing is in key order, so the renditions of one asset arrive together;
        // the asset is complete when the next key starts (or the listing ends).
        string? current = null;
        var lastModified = DateTimeOffset.MinValue;
        string? continuation = null;
        do
        {
            var page = await _client.ListObjectsV2Async(
                new ListObjectsV2Request { BucketName = _bucket, Prefix = keyPrefix, ContinuationToken = continuation },
                cancellationToken);
            foreach (var item in page.S3Objects ?? [])
            {
                var slash = item.Key.IndexOf('/', StringComparison.Ordinal);
                var key = slash < 0 ? item.Key : item.Key[..slash];
                var written = item.LastModified is { } at
                    ? new DateTimeOffset(DateTime.SpecifyKind(at.ToUniversalTime(), DateTimeKind.Utc))
                    : DateTimeOffset.MaxValue;
                if (key != current)
                {
                    if (current is not null)
                        yield return new StoredMediaAsset(MediaRef.From(current), lastModified);
                    current = key;
                    lastModified = written;
                }
                else if (written > lastModified)
                {
                    lastModified = written;
                }
            }

            continuation = page.IsTruncated == true ? page.NextContinuationToken : null;
        }
        while (continuation is not null);

        if (current is not null)
            yield return new StoredMediaAsset(MediaRef.From(current), lastModified);
    }

    private static string ObjectKey(MediaRef reference, MediaVariant variant) => $"{reference.Key}/{variant}";
}
