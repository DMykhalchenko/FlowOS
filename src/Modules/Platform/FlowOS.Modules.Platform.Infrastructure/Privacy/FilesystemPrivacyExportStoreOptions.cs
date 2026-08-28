// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.Privacy;

/// <summary>
/// Configuration for <see cref="FilesystemPrivacyExportStore"/> (dev adapter). Bound from
/// <c>Privacy:Export:Filesystem</c>; <see cref="RootPath"/> is the directory archives are written under.
/// </summary>
public sealed class FilesystemPrivacyExportStoreOptions
{
    public string RootPath { get; set; } = string.Empty;
}
