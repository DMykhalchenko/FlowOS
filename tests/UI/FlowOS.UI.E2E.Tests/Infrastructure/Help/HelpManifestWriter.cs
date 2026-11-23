using System.Text.Json;
using FlowOS.Web.Help;

namespace FlowOS.UI.E2E.Tests.Infrastructure.Help;

/// <summary>
/// Writes wwwroot/help/shots/manifest.json. A run that photographed only some articles (a filter, a failure halfway) keeps the other articles' shots from the manifest already there — a partial run never erases pictures
/// it did not retake — and replaces exactly the articles it did.
/// </summary>
public static class HelpManifestWriter
{
    public const string FileName = "manifest.json";

    public static HelpShotManifest Merge(HelpShotManifest? existing, string window, string? commit, DateTimeOffset capturedAt, IReadOnlyCollection<HelpShot> taken)
    {
        var retaken = taken.Select(s => s.Slug).ToHashSet(StringComparer.Ordinal);
        // A kept picture keeps the commit it was taken at; one written before rows carried a commit is stamped with the manifest's, the last place the file said it was current. A retaken one takes this run's.
        var kept = existing?.Shots.Where(s => !retaken.Contains(s.Slug)).Select(s => s with { Commit = s.Commit ?? existing.Commit }) ?? [];
        var stamped = taken.Select(s => s with { Commit = commit });

        var shots = kept.Concat(stamped)
            .OrderBy(s => s.Slug, StringComparer.Ordinal)
            .ThenBy(s => s.Step)
            .ThenBy(s => s.Width)
            .ThenBy(s => s.Theme, StringComparer.Ordinal)
            .ToList();

        return new HelpShotManifest(window, commit, capturedAt, shots);
    }

    public static HelpShotManifest? Read(string directory)
    {
        var path = Path.Combine(directory, FileName);
        if (!File.Exists(path))
            return null;

        try
        {
            return JsonSerializer.Deserialize<HelpShotManifest>(File.ReadAllText(path), HelpShotManifest.Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static void Write(string directory, HelpShotManifest manifest)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, FileName), JsonSerializer.Serialize(manifest, HelpShotManifest.Json) + "\n");
    }
}
