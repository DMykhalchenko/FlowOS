using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Privacy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>
/// #4617 — which adapter a stand's configuration actually selects, and the two mistakes it refuses.
/// </summary>
/// <remarks>
/// Both refusals exist because the failure they prevent is silent and late. An export is assembled in
/// answer to a legal deadline, not on a page view, so a store that is wrong is discovered days after the
/// deploy that made it wrong — by which time somebody has been sent a link to bytes that are not there.
/// </remarks>
public sealed class PrivacyExportStoreSelectionTests
{
    private static readonly Dictionary<string, string?> R2Config = new()
    {
        ["Privacy:Export:Store"] = "r2",
        ["Privacy:Export:R2:ServiceUrl"] = "https://account.r2.cloudflarestorage.com",
        ["Privacy:Export:R2:BucketName"] = "flowos-privacy-exports",
        ["Privacy:Export:R2:AccessKeyId"] = "test-key",
        ["Privacy:Export:R2:SecretAccessKey"] = "test-secret",
    };

    private static IPrivacyExportStore ResolveStore(Dictionary<string, string?> config)
        => new ServiceCollection()
            .AddPrivacyExportStore(new ConfigurationBuilder().AddInMemoryCollection(config).Build())
            .BuildServiceProvider()
            .GetRequiredService<IPrivacyExportStore>();

    [Fact]
    public void DefaultsToTheFilesystemAdapter()
    {
        var store = ResolveStore(new() { ["Privacy:Export:Filesystem:RootPath"] = "/tmp/flowos-exports" });
        Assert.IsType<FilesystemPrivacyExportStore>(store);
    }

    [Fact]
    public void R2Selection_ResolvesTheR2Adapter()
    {
        Assert.IsType<R2PrivacyExportStore>(ResolveStore(R2Config));
    }

    // The export store is deliberately a different bucket from the media store, so a stand that configures
    // one says nothing about the other. Selecting r2 with half the credentials must not boot.
    [Fact]
    public void R2Selection_WithIncompleteCredentials_FailsFast()
    {
        var error = Assert.Throws<InvalidOperationException>(() => ResolveStore(new()
        {
            ["Privacy:Export:Store"] = "r2",
            ["Privacy:Export:R2:BucketName"] = "flowos-privacy-exports",
        }));

        Assert.Equal("privacy.export_r2_configuration_required", error.Message);
    }

    // The likelier of the two mistakes, and the one nothing else would report: four secrets filled in and
    // the one-word selector forgotten. Without this the stand boots happily on the filesystem adapter,
    // whose root no volume backs, and every dossier is lost on the next container recreate.
    [Fact]
    public void CredentialsWithNoSelector_FailFast()
    {
        var error = Assert.Throws<InvalidOperationException>(() => ResolveStore(new()
        {
            ["Privacy:Export:R2:ServiceUrl"] = "https://account.r2.cloudflarestorage.com",
            ["Privacy:Export:R2:BucketName"] = "flowos-privacy-exports",
            ["Privacy:Export:R2:AccessKeyId"] = "test-key",
            ["Privacy:Export:R2:SecretAccessKey"] = "test-secret",
        }));

        Assert.Equal("privacy.export_r2_credentials_without_selector", error.Message);
    }

    // An empty line in the dotenv is what .env.example ships, so it must read as "not configured" rather
    // than as a credential — otherwise copying the example refuses to boot.
    [Fact]
    public void EmptyCredentialLines_AreNotCredentials()
    {
        var store = ResolveStore(new()
        {
            ["Privacy:Export:Store"] = "",
            ["Privacy:Export:R2:ServiceUrl"] = "",
            ["Privacy:Export:R2:BucketName"] = "",
            ["Privacy:Export:Filesystem:RootPath"] = "/tmp/flowos-exports",
        });

        Assert.IsType<FilesystemPrivacyExportStore>(store);
    }
}
