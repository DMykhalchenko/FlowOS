// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web;

// The cache-bust token a component appends to a hand-linked asset. The host computes it from the served bytes at
// startup (AssetVersionStamp); the library only reads it, so it needs no web root.
internal static class AssetVersion
{
    public static string Current { get; set; } = "0";
}
