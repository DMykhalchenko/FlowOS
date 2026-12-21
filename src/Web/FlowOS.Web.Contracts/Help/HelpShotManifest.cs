// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlowOS.Web.Help;

/// <summary>The rectangle of the marked control inside the image, in image pixels — read from the SAME capture run as the image (tests/UI), never placed by hand.</summary>
public sealed record HelpShotMarker(int X, int Y, int Width, int Height);

/// <summary>
/// One screenshot of one step: <see cref="File"/> is relative to wwwroot/help/shots/. <see cref="Width"/> is the viewport the run used (390 or 1440), <see cref="Theme"/> is "light" or "dark". <see cref="Commit"/> is the build the
/// picture was taken at — a partial run keeps the other articles' pictures, so the manifest's own commit says only where the LAST run was; null in a row written before this field existed.
/// </summary>
public sealed record HelpShot(string Slug, int Step, int Width, string Theme, string File, int ImageWidth, int ImageHeight, HelpShotMarker Marker, string? Commit = null);

/// <summary>
/// wwwroot/help/shots/manifest.json — the one contract between the capture run (tests/UI writes it) and the pages (read it). <see cref="Window"/> is the release window of the run, <see cref="Commit"/> the build of the stand
/// it photographed: the staleness check asks git whether a page the article describes changed after it. This file is compiled into both projects, so the writer and the reader cannot disagree.
/// </summary>
public sealed record HelpShotManifest(string? Window, string? Commit, DateTimeOffset? CapturedAt, List<HelpShot> Shots)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };
}
