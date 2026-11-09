// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.FileProviders;

namespace FlowOS.Web.Help;

/// <summary>The rectangle of the marked control inside the image, in image pixels — read from the SAME capture run as the image (tests/UI), never placed by hand.</summary>
public sealed record HelpShotMarker(int X, int Y, int Width, int Height);

/// <summary>One screenshot of one step: <see cref="File"/> is relative to wwwroot/help/shots/. <see cref="Width"/> is the viewport the run used (390 or 1440), <see cref="Theme"/> is "light" or "dark".</summary>
public sealed record HelpShot(string Slug, int Step, int Width, string Theme, string File, int ImageWidth, int ImageHeight, HelpShotMarker Marker);

public interface IHelpShotCatalogue
{
    /// <summary>The release window of the run that took the pictures, or null when there is no run yet.</summary>
    string? Window { get; }

    IReadOnlyList<HelpShot> For(string slug, int step);
}

// wwwroot/help/shots/manifest.json is written by the capture run and committed with its pictures. It is re-read when the file
// changes, so a deployed run needs no restart. A missing or unreadable manifest is "no pictures yet": the article still reads.
public sealed class WebRootHelpShotCatalogue(IFileProvider webRoot) : IHelpShotCatalogue
{
    public const string ManifestPath = "help/shots/manifest.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _gate = new();
    private DateTimeOffset _loadedFrom = DateTimeOffset.MinValue;
    private Loaded _loaded = Loaded.Empty;

    public string? Window => Current().Window;

    public IReadOnlyList<HelpShot> For(string slug, int step) =>
        Current().Shots.TryGetValue((slug, step), out var shots) ? shots : [];

    private Loaded Current()
    {
        var file = webRoot.GetFileInfo(ManifestPath);
        lock (_gate)
        {
            if (!file.Exists)
                return _loaded = Loaded.Empty;
            if (file.LastModified == _loadedFrom)
                return _loaded;

            _loadedFrom = file.LastModified;
            _loaded = Read(file);
            return _loaded;
        }
    }

    private static Loaded Read(IFileInfo file)
    {
        try
        {
            using var stream = file.CreateReadStream();
            var manifest = JsonSerializer.Deserialize<ManifestFile>(stream, Json);
            if (manifest is null)
                return Loaded.Empty;

            var shots = manifest.Shots
                .GroupBy(s => (s.Slug, s.Step))
                .ToDictionary(g => g.Key, g => (IReadOnlyList<HelpShot>)[.. g]);
            return new Loaded(manifest.Window, shots);
        }
        catch (JsonException)
        {
            return Loaded.Empty;
        }
    }

    private sealed record ManifestFile(string? Window, List<HelpShot> Shots);

    private sealed record Loaded(string? Window, IReadOnlyDictionary<(string Slug, int Step), IReadOnlyList<HelpShot>> Shots)
    {
        public static readonly Loaded Empty = new(null, new Dictionary<(string Slug, int Step), IReadOnlyList<HelpShot>>());
    }
}
