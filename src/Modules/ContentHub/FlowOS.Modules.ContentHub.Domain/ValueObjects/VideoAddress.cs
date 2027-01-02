// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

/// <summary>A video a written page may show in itself: YouTube and Vimeo, and nothing else (owner, 2027-01-02, #14085). The policy of the site's responses names the same two players.</summary>
public static partial class VideoAddress
{
    public const string YouTubePlayer = "https://www.youtube-nocookie.com";
    public const string VimeoPlayer = "https://player.vimeo.com";

    /// <summary>The player of the video behind the address a person copies, or null when it is not a video of the two.</summary>
    public static string? PlayerOf(string? address)
    {
        var typed = address?.Trim() ?? string.Empty;
        if (!typed.Contains("://", StringComparison.Ordinal))
            typed = "https://" + typed;
        if (!Uri.TryCreate(typed, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) || !uri.IsDefaultPort)
            return null;

        var path = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return uri.Host.ToLowerInvariant() switch
        {
            "youtu.be" => path is [var id] ? YouTube(id, uri) : null,
            "youtube.com" or "www.youtube.com" or "m.youtube.com" or "www.youtube-nocookie.com" => path switch
            {
                ["watch"] => YouTube(Parameter(uri, "v"), uri),
                ["embed" or "shorts" or "live", var id] => YouTube(id, uri),
                _ => null,
            },
            "vimeo.com" or "www.vimeo.com" => path switch
            {
                [var id] => Vimeo(id, Parameter(uri, "h")),
                // The second part is the key of a video shown by its link only.
                [var id, var key] => Vimeo(id, key),
                _ => null,
            },
            "player.vimeo.com" => path is ["video", var id] ? Vimeo(id, Parameter(uri, "h")) : null,
            _ => null,
        };
    }

    private static string? YouTube(string? id, Uri uri)
    {
        if (id is null || !YouTubeId().IsMatch(id))
            return null;

        var from = (Parameter(uri, "t") ?? Parameter(uri, "start"))?.TrimEnd('s');
        return $"{YouTubePlayer}/embed/{id}{(int.TryParse(from, out var seconds) && seconds > 0 ? $"?start={seconds}" : "")}";
    }

    private static string? Vimeo(string id, string? key) =>
        !Digits().IsMatch(id) || (key is not null && !Key().IsMatch(key)) ? null : $"{VimeoPlayer}/video/{id}{(key is null ? "" : $"?h={key}")}";

    private static string? Parameter(Uri uri, string name) =>
        uri.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).FirstOrDefault(p => p.Length == 2 && p[0] == name)?[1];

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{11}\z")]
    private static partial Regex YouTubeId();

    [GeneratedRegex(@"\A[0-9]{1,15}\z")]
    private static partial Regex Digits();

    [GeneratedRegex(@"\A[0-9a-f]{6,40}\z")]
    private static partial Regex Key();
}
