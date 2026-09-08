// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

/// <summary>Configuration key <c>Signing:Artifacts:Filesystem</c> for <see cref="FilesystemSignedArtifactStore"/>.</summary>
public sealed class FilesystemSignedArtifactStoreOptions
{
    public string RootPath { get; init; } = string.Empty;
}
