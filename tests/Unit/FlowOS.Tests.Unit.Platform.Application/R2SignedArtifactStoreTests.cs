// SPDX-License-Identifier: Apache-2.0
using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>
/// #5363 — the R2 adapter behind <c>ISignedArtifactStore</c>, against a substituted S3 client.
/// </summary>
public sealed class R2SignedArtifactStoreTests
{
    private const string Bucket = "flowos-signed-artifacts";

    private readonly IAmazonS3 _client = Substitute.For<IAmazonS3>();

    private R2SignedArtifactStore CreateStore()
        => new(_client, Options.Create(new R2SignedArtifactStoreOptions { BucketName = Bucket }));

    [Fact]
    public async Task PutAsync_WritesTheReferenceWithTheP7sExtensionToThePrivateBucket()
    {
        PutObjectRequest? sent = null;
        _client.PutObjectAsync(Arg.Do<PutObjectRequest>(r => sent = r), Arg.Any<CancellationToken>())
            .Returns(new PutObjectResponse());

        await CreateStore().PutAsync("filekey/abc/123", [1, 2, 3]);

        Assert.NotNull(sent);
        Assert.Equal(Bucket, sent.BucketName);
        Assert.Equal("filekey/abc/123.p7s", sent.Key);
        Assert.True(sent.DisablePayloadSigning);
    }

    [Fact]
    public async Task GetAsync_ForAMissingKey_ReturnsNull()
    {
        _client.GetObjectAsync(Bucket, "filekey/abc/123.p7s", Arg.Any<CancellationToken>())
            .Returns<GetObjectResponse>(_ => throw new AmazonS3Exception("gone") { StatusCode = HttpStatusCode.NotFound });

        Assert.Null(await CreateStore().GetAsync("filekey/abc/123"));
    }

    [Fact]
    public async Task GetAsync_ForAnAuthFailure_Propagates()
    {
        _client.GetObjectAsync(Bucket, "filekey/abc/123.p7s", Arg.Any<CancellationToken>())
            .Returns<GetObjectResponse>(_ => throw new AmazonS3Exception("denied") { StatusCode = HttpStatusCode.Forbidden });

        await Assert.ThrowsAsync<AmazonS3Exception>(() => CreateStore().GetAsync("filekey/abc/123"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("../escape")]
    public async Task PutAsync_RejectsAnInvalidReference(string reference)
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateStore().PutAsync(reference, [1]));

        Assert.Equal("platform.signing.invalid_artifact_reference", error.Message);
    }

    [Fact]
    public void Construction_WithoutABucket_Throws()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => new R2SignedArtifactStore(_client, Options.Create(new R2SignedArtifactStoreOptions())));

        Assert.Equal("platform.signing.artifact_r2_bucket_required", error.Message);
    }
}
