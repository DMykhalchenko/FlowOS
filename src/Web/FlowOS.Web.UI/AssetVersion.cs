// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web;

// The cache-bust tokens of the hand-linked assets. The host computes them from the served bytes at startup
// (AssetVersionStamp); the library only reads them, so it needs no web root.
internal static class AssetVersion
{
    // The token of the whole build: the service worker's identity, and what a file the host did not hash falls back to.
    public static string Current { get; set; } = "0";

    // Web-root-relative path → the token of that file's own bytes (#13884).
    public static IReadOnlyDictionary<string, string> Files { get; set; } = new Dictionary<string, string>();

    // The token a link to this file carries: it changes only when the file does, so an unchanged file keeps its address, and its
    // place in the browser's cache, across releases.
    public static string Of(string path) => Files.TryGetValue(path, out var version) ? version : Current;

    public static string OfScript(string name) => Of("js/" + name + ".js");
}
