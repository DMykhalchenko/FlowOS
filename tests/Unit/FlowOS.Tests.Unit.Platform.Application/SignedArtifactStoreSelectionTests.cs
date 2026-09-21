// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>
/// #5363 — which adapter a stand's configuration selects for signed artefacts, and the two mistakes it
/// refuses. A signed artefact is legal evidence, so a wrong store is discovered only when a signer's
/// artefact is needed and is not there.
/// </summary>
public sealed class SignedArtifactStoreSelectionTests
{
    private static readonly Dictionary<string, string?> R2Config = new()
    {
        ["Signing:Artifacts:Store"] = "r2",
        ["Signing:Artifacts:R2:ServiceUrl"] = "https://account.r2.cloudflarestorage.com",
        ["Signing:Artifacts:R2:BucketName"] = "flowos-signed-artifacts",
        ["Signing:Artifacts:R2:AccessKeyId"] = "test-key",
        ["Signing:Artifacts:R2:SecretAccessKey"] = "test-secret",
    };

    private static ISignedArtifactStore ResolveStore(Dictionary<string, string?> config)
        => new ServiceCollection()
            .AddSignedArtifactStore(new ConfigurationBuilder().AddInMemoryCollection(config).Build())
            .BuildServiceProvider()
            .GetRequiredService<ISignedArtifactStore>();

    [Fact]
    public void DefaultsToTheFilesystemAdapter()
    {
        var store = ResolveStore(new() { ["Signing:Artifacts:Filesystem:RootPath"] = "/tmp/flowos-signed" });
        Assert.IsType<FilesystemSignedArtifactStore>(store);
    }

    [Fact]
    public void R2Selection_ResolvesTheR2Adapter()
    {
        Assert.IsType<R2SignedArtifactStore>(ResolveStore(R2Config));
    }

    [Fact]
    public void R2Selection_WithIncompleteCredentials_FailsFast()
    {
        var error = Assert.Throws<InvalidOperationException>(() => ResolveStore(new()
        {
            ["Signing:Artifacts:Store"] = "r2",
            ["Signing:Artifacts:R2:BucketName"] = "flowos-signed-artifacts",
        }));

        Assert.Equal("platform.signing.artifact_r2_configuration_required", error.Message);
    }

    [Fact]
    public void CredentialsWithNoSelector_FailFast()
    {
        var error = Assert.Throws<InvalidOperationException>(() => ResolveStore(new()
        {
            ["Signing:Artifacts:R2:ServiceUrl"] = "https://account.r2.cloudflarestorage.com",
            ["Signing:Artifacts:R2:BucketName"] = "flowos-signed-artifacts",
            ["Signing:Artifacts:R2:AccessKeyId"] = "test-key",
            ["Signing:Artifacts:R2:SecretAccessKey"] = "test-secret",
        }));

        Assert.Equal("platform.signing.artifact_r2_credentials_without_selector", error.Message);
    }

    [Fact]
    public void EmptyCredentialLines_AreNotCredentials()
    {
        var store = ResolveStore(new()
        {
            ["Signing:Artifacts:Store"] = "",
            ["Signing:Artifacts:R2:ServiceUrl"] = "",
            ["Signing:Artifacts:R2:BucketName"] = "",
            ["Signing:Artifacts:Filesystem:RootPath"] = "/tmp/flowos-signed",
        });

        Assert.IsType<FilesystemSignedArtifactStore>(store);
    }
}
