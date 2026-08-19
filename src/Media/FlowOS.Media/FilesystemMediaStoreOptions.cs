// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Media;

/// <summary>
/// Configuration for <see cref="FilesystemMediaStore"/> (dev/interim adapter). Bound from the
/// <c>Media:Filesystem</c> configuration section. <see cref="RootPath"/> is the directory under
/// which opaque-key folders are written.
/// </summary>
public sealed class FilesystemMediaStoreOptions
{
    public string RootPath { get; set; } = string.Empty;
}
