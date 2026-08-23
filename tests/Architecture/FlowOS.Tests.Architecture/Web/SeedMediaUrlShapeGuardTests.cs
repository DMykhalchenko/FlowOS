using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #3328 — a media key is not a URL, and the two live one letter apart in the model.
///
/// <c>MediaUploadService.UploadAsync</c> returns an opaque <c>Key</c> (<c>t.&lt;tenant&gt;.&lt;object&gt;</c>).
/// Two different fields consume it, and the field NAMES are the contract:
///   · <c>FlowOSUser.AvatarRef</c> — a <b>ref</b>. A bare key is correct.
///   · <c>Hall.PhotoUrl</c> / <c>ScheduleSlot.CoverImageUrl</c> — a <b>URL</b>. Every consumer renders it
///     RAW into an <c>img src</c>, so it must be <c>/media/{key}</c>.
///
/// The upload paths always got this right (<c>HostCalendarClient.UploadHallPhotoAsync</c> and
/// <c>ScheduleAdminClient</c> both return <c>$"/media/{mediaRef}"</c>). The SEEDERS did not: they assigned a
/// bare <c>.Key</c> to a hall photo, so a seeded hall's photo resolved against the SPA router instead of the
/// media endpoint and rendered as a broken image — on <c>/practitioner/venues</c> for every seeded studio,
/// and on staging, which runs the reference profile.
///
/// It survived because <b>the wrong value is not a missing value</b>. Every reasonable assertion anyone
/// would write — <c>PhotoUrl is not null</c>, "the seeder set a photo" — passes on the broken data, and the
/// column looks populated in the database. Nothing short of rendering it, or checking its SHAPE, can tell
/// the two apart. So this guard checks the shape.
///
/// It was found by opening the page, not by reading the code, and only because #3304 pointed a second
/// surface at the same field.
/// </summary>
public sealed class SeedMediaUrlShapeGuardTests
{
    // #4328 — TWO roots, not one. The «Синтез» provisioning that both staging and production share moved
    // out of Seeding/ into Studios/, and a guard scoped to the folder the code used to live in is a guard
    // that stops watching the moment the code moves — silently, and looking exactly as green as before.
    private static readonly string[] Roots =
    [
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Seeding"),
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Studios"),
    ];

    private static IEnumerable<string> SourceFiles() =>
        Roots.SelectMany(root => Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories));

    // A media upload whose result is assigned to something named like an image URL. The name is the whole
    // signal: `*Ref` is deliberately NOT matched, because a bare key is the correct value there.
    private static readonly Regex ImageUrlFromUpload = new(
        @"\b\w*(?:[Pp]hoto|[Cc]over|[Ii]mage)\w*\s*=\s*(?<rhs>[^;]*?UploadAsync[^;]*?\.Key[^;]*);",
        RegexOptions.Singleline | RegexOptions.Compiled);

    [Fact]
    public void SeededImageUrls_AreServableUrls_NotBareMediaKeys()
    {
        var offenders = new List<string>();

        foreach (var file in SourceFiles())
        {
            var text = File.ReadAllText(file);
            foreach (Match match in ImageUrlFromUpload.Matches(text))
            {
                if (!match.Groups["rhs"].Value.Contains("/media/", StringComparison.Ordinal))
                    offenders.Add($"{Path.GetFileName(file)}: {Collapse(match.Value)}");
            }
        }

        Assert.True(offenders.Count == 0,
            "A seeded image URL was stored as a bare media key. Hall.PhotoUrl / ScheduleSlot.CoverImageUrl "
            + "are rendered raw into an img src, so a bare key never loads (#3328). Wrap it: "
            + "$\"/media/{(await ...UploadAsync(...)).Key}\". Offenders:"
            + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    // The guard is only worth having if it can still SEE the shape it forbids. If the seeders stop uploading
    // images altogether, or the call is renamed, the test above starts passing vacuously — green because it
    // matched nothing, which reads identically to green because everything was correct. So: assert the
    // pattern still finds the real call sites.
    [Fact]
    public void TheGuard_StillMatchesTheRealSeederUploads()
    {
        var matches = SourceFiles().Sum(f => ImageUrlFromUpload.Matches(File.ReadAllText(f)).Count);

        Assert.True(matches >= 2,
            $"Expected the seeders' hall-photo uploads to be matched by this guard, found {matches}. "
            + "Either the seeders changed shape (update the pattern) or this guard has gone blind (#3328).");
    }

    private static string Collapse(string value) =>
        Regex.Replace(value, @"\s+", " ").Trim();

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
