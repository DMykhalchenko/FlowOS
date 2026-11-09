// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using Microsoft.Extensions.FileProviders;

namespace FlowOS.Web.Help;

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
            var manifest = JsonSerializer.Deserialize<HelpShotManifest>(stream, HelpShotManifest.Json);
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

    private sealed record Loaded(string? Window, IReadOnlyDictionary<(string Slug, int Step), IReadOnlyList<HelpShot>> Shots)
    {
        public static readonly Loaded Empty = new(null, new Dictionary<(string Slug, int Step), IReadOnlyList<HelpShot>>());
    }
}
