// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Media;

/// <summary>Where a stored photo is read from: a page of the server names the file under its own <c>/media/</c>; the app is not the server that keeps it, so its clients bring the whole address (#13874, #13892).</summary>
public static class MediaAddress
{
    public static string Of(string mediaRef) => mediaRef.StartsWith("http", StringComparison.Ordinal) ? mediaRef : $"/media/{mediaRef}";
}
