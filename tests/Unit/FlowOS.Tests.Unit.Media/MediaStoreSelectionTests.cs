using FlowOS.Media;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Media;

public sealed class MediaStoreSelectionTests
{
    private static IMediaStore ResolveStore(Dictionary<string, string?> config)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(config).Build();
        return new ServiceCollection()
            .AddMediaCapability(configuration)
            .BuildServiceProvider()
            .GetRequiredService<IMediaStore>();
    }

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
        var store = ResolveStore(new()
        {
            ["Media:Store"] = "r2",
            ["Media:R2:ServiceUrl"] = "https://account.r2.cloudflarestorage.com",
            ["Media:R2:BucketName"] = "flowos-media",
            ["Media:R2:AccessKeyId"] = "test-key",
            ["Media:R2:SecretAccessKey"] = "test-secret",
        });
        Assert.IsType<R2MediaStore>(store);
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
