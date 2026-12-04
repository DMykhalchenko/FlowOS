using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.Media;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Media;

public sealed class R2MediaStoreTests
{
    private const string Bucket = "flowos-media";
    private static readonly MediaRef Reference = MediaRef.From("t.deadbeefdeadbeefdeadbeefdeadbeef.cafef00dcafef00dcafef00dcafef00d");

    private static R2MediaStore Store(IAmazonS3 client) =>
        new(client, Options.Create(new R2MediaStoreOptions { BucketName = Bucket }));

    [Fact]
    public void Constructor_RejectsMissingBucket()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => new R2MediaStore(Substitute.For<IAmazonS3>(), Options.Create(new R2MediaStoreOptions())));
        Assert.Equal("media.r2_bucket_required", ex.Message);
    }

    [Fact]
    public async Task PutAsync_WritesObjectUnderTheVariantKey()
    {
        var client = Substitute.For<IAmazonS3>();

        await Store(client).PutAsync(Reference, MediaVariant.Thumbnail, new MediaContent([1, 2, 3], "image/png"));

        await client.Received(1).PutObjectAsync(
            Arg.Is<PutObjectRequest>(r =>
                r.BucketName == Bucket
                && r.Key == $"{Reference.Key}/Thumbnail"
                && r.ContentType == "image/png"),
            Arg.Any<CancellationToken>());
    }

    // #2800 — R2 rejects the SDK's default streaming payload signature
    // ("STREAMING-AWS4-HMAC-SHA256-PAYLOAD not implemented"), which broke every upload live on
    // staging. The put MUST disable payload signing (→ UNSIGNED-PAYLOAD, safe over TLS). This guards
    // the fix in ordinary CI, where the RequiresR2 smoke test is skipped for lack of credentials — the
    // exact gap that let this ship. If a refactor drops the flag, this fails without needing R2.
    [Fact]
    public async Task PutAsync_DisablesPayloadSigning_ForR2Compatibility()
    {
        var client = Substitute.For<IAmazonS3>();

        await Store(client).PutAsync(Reference, MediaVariant.Original, new MediaContent([1, 2, 3], "image/png"));

        await client.Received(1).PutObjectAsync(
            Arg.Is<PutObjectRequest>(r => r.DisablePayloadSigning == true),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_ReturnsBytesAndContentType()
    {
        var client = Substitute.For<IAmazonS3>();
        var response = new GetObjectResponse { ResponseStream = new MemoryStream([9, 8, 7]) };
        response.Headers.ContentType = "image/webp";
        client.GetObjectAsync(Bucket, $"{Reference.Key}/Original", Arg.Any<CancellationToken>()).Returns(response);

        var content = await Store(client).GetAsync(Reference, MediaVariant.Original);

        Assert.NotNull(content);
        Assert.Equal(new byte[] { 9, 8, 7 }, content!.Bytes);
        Assert.Equal("image/webp", content.ContentType);
    }

    [Fact]
    public async Task GetAsync_ReturnsNullWhenObjectMissing()
    {
        var client = Substitute.For<IAmazonS3>();
        client.GetObjectAsync(Bucket, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<Task<GetObjectResponse>>(_ => throw new AmazonS3Exception("missing") { StatusCode = HttpStatusCode.NotFound });

        Assert.Null(await Store(client).GetAsync(Reference, MediaVariant.Original));
    }

    [Fact]
    public async Task DeleteAsync_RemovesEveryVariantKey()
    {
        var client = Substitute.For<IAmazonS3>();

        await Store(client).DeleteAsync(Reference);

        await client.Received(1).DeleteObjectsAsync(
            Arg.Is<DeleteObjectsRequest>(r =>
                r.BucketName == Bucket
                && r.Objects.Any(o => o.Key == $"{Reference.Key}/Original")
                && r.Objects.Any(o => o.Key == $"{Reference.Key}/Thumbnail")),
            Arg.Any<CancellationToken>());
    }

    // #12136 — objects are {key}/{variant}; the listing pages through the bucket and folds the renditions of one asset
    // into one entry, carrying the newest write, also when an asset's renditions straddle two pages.
    [Fact]
    public async Task ListAsync_FoldsRenditionsIntoOneAssetEach_AcrossPages()
    {
        var client = Substitute.For<IAmazonS3>();
        var early = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var late = early.AddHours(5);
        client.ListObjectsV2Async(Arg.Is<ListObjectsV2Request>(r => r.ContinuationToken == null), Arg.Any<CancellationToken>())
            .Returns(new ListObjectsV2Response
            {
                S3Objects = [Object("p.aaa/Original", early), Object("p.bbb/Original", early)],
                IsTruncated = true,
                NextContinuationToken = "next",
            });
        client.ListObjectsV2Async(Arg.Is<ListObjectsV2Request>(r => r.ContinuationToken == "next"), Arg.Any<CancellationToken>())
            .Returns(new ListObjectsV2Response { S3Objects = [Object("p.bbb/Thumbnail", late)], IsTruncated = false });

        var listed = await Store(client).ListAsync("p.").ToListAsync();

        Assert.Equal(["p.aaa", "p.bbb"], listed.Select(a => a.Reference.Key));
        Assert.Equal(new DateTimeOffset(late), listed[1].LastModified);
        await client.Received(2).ListObjectsV2Async(
            Arg.Is<ListObjectsV2Request>(r => r.BucketName == Bucket && r.Prefix == "p."), Arg.Any<CancellationToken>());
    }

    private static S3Object Object(string key, DateTime lastModified) => new() { Key = key, LastModified = lastModified };
}
