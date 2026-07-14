using Amazon.Runtime;
using Amazon.S3;
using FlowOS.Media;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Media;

public sealed class MediaStoreSelectionTests
{
    private static readonly Dictionary<string, string?> R2Config = new()
    {
        ["Media:Store"] = "r2",
        ["Media:R2:ServiceUrl"] = "https://account.r2.cloudflarestorage.com",
        ["Media:R2:BucketName"] = "flowos-media",
        ["Media:R2:AccessKeyId"] = "test-key",
        ["Media:R2:SecretAccessKey"] = "test-secret",
    };

    private static IServiceProvider BuildProvider(Dictionary<string, string?> config)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(config).Build();
        return new ServiceCollection().AddMediaCapability(configuration).BuildServiceProvider();
    }

    private static IMediaStore ResolveStore(Dictionary<string, string?> config)
        => BuildProvider(config).GetRequiredService<IMediaStore>();

    [Fact]
    public void DefaultsToFilesystemStore()
    {
        var store = ResolveStore(new() { ["Media:Filesystem:RootPath"] = "/tmp/flowos-media" });
        Assert.IsType<FilesystemMediaStore>(store);
    }

    [Fact]
    public void UnknownStoreValue_FallsBackToFilesystem()
    {
        var store = ResolveStore(new()
        {
            ["Media:Store"] = "azure",
            ["Media:Filesystem:RootPath"] = "/tmp/flowos-media",
        });
        Assert.IsType<FilesystemMediaStore>(store);
    }

    [Fact]
    public void R2Selection_ResolvesR2Store()
    {
        var store = ResolveStore(R2Config);
        Assert.IsType<R2MediaStore>(store);
    }

    // #2751 — the SDK's WHEN_SUPPORTED default streams PutObject with a trailing checksum
    // (STREAMING-AWS4-HMAC-SHA256-PAYLOAD-TRAILER signing) that R2 does not implement, so every
    // upload failed with AmazonS3Exception. Pins WHEN_REQUIRED so a future edit can't reintroduce it.
    [Fact]
    public void R2Client_DoesNotUseUnsupportedChecksumTrailerStreaming()
    {
        var client = BuildProvider(R2Config).GetRequiredService<IAmazonS3>();
        Assert.Equal(RequestChecksumCalculation.WHEN_REQUIRED, client.Config.RequestChecksumCalculation);
    }

    [Fact]
    public void R2Selection_WithIncompleteConfig_FailsFast()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => ResolveStore(new()
        {
            ["Media:Store"] = "r2",
            ["Media:R2:BucketName"] = "flowos-media",
        }));
        Assert.Equal("media.r2_configuration_required", ex.Message);
    }
}
