using System.Text.RegularExpressions;
namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #2662 — there is ONE upload control, and a raw `InputFile` outside it is how there came to be four.
///
/// The owner said the photo-upload controls "are not styled everywhere". They could not be: there was no
/// upload control at all. The gallery, the avatar, the hall photo and the class cover had each hand-rolled
/// their own, with their own class names and their own chrome — four copies of one idea, drifting apart.
///
/// The cost was not cosmetic. Every copy re-derived the same two traps from scratch:
///   · `InputFile` has no working `disabled` (#2487) — the LABEL must be the interactive surface;
///   · a string parameter without `@` is a literal (#2658) — which left the gallery's «Додати фото»
///     disabled from the day it shipped, for everyone, forever, while compiling and passing every test.
///
/// A fifth copy would have re-derived them again. So: `FlowUpload` owns the raw `InputFile`, and nobody else
/// may hold one. The allowlist below is the surfaces not yet migrated, each with the reason — it shrinks to
/// nothing, and never grows.
/// </summary>
public sealed class UploadControlGuardTests
{
    private static readonly string WebRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    private static readonly Dictionary<string, string> NotYetMigrated = new(StringComparer.Ordinal)
    {
        // The one that IS the control.
        ["FlowUpload.razor"] = "owns the InputFile — that is the point",

        // #2933 removed Profile.razor from here. Its entry read "the image IS the trigger — a different
        // affordance, not a copy", which was TRUE and still wrong: a shape this control could not draw was
        // accepted as a reason to keep a second uploader, and the avatar then inherited nothing FlowUpload
        // learned — not #2821's ::deep hide rule, and not the crop, on the one surface where framing
        // matters most. The fix was a parameter (`TriggerContent`, spec law 1a), not an exemption. An
        // allowlist entry that explains WHY a file is different is the most durable kind: nobody deletes
        // a reason. So: a different affordance is not a reason to be on this list.

        // Being changed concurrently by #2651 (its accept="image/*" is broader than the server allowlist).
        // Migrated the moment that lands — two agents must not rewrite one file at once.
        ["CreateSlotPage.razor"] = "class cover — held for #2651, then migrated",
    };

    [Fact]
    public void OnlyFlowUpload_HoldsARawInputFile()
    {
        var files = Directory.EnumerateFiles(WebRoot, "*.razor", SearchOption.AllDirectories).ToList();
        Assert.True(files.Count > 0, "No .razor files found — the guard is scanning nothing.");

        var offenders = files
            .Where(f => HoldsAnInputFile(File.ReadAllText(f)))
            .Where(f => !NotYetMigrated.ContainsKey(Path.GetFileName(f)))
            .Select(f => Path.GetRelativePath(WebRoot, f))
            .OrderBy(x => x)
            .ToList();

        Assert.True(offenders.Count == 0,
            "A raw <InputFile> outside FlowUpload — this is the fifth hand-rolled uploader, and it will "
            + "re-derive #2487's disabled trap and #2658's literal-parameter trap on its own (#2662). "
            + "Use <FlowUpload>:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, offenders.Select(o => "  - " + o)));
    }

    // An allowlist that names files which no longer exist is an allowlist nobody trusts — and it hides the
    // day a surface is migrated. Same shape as WebClientScopeIsolationGuardTests' staleness check.
    [Fact]
    public void TheAllowlist_NamesOnlyFilesThatStillHoldAnInputFile()
    {
        var holders = Directory
            .EnumerateFiles(WebRoot, "*.razor", SearchOption.AllDirectories)
            .Where(f => HoldsAnInputFile(File.ReadAllText(f)))
            .Select(Path.GetFileName)
            .ToHashSet(StringComparer.Ordinal);

        var stale = NotYetMigrated.Keys.Where(name => !holders.Contains(name)).ToList();

        Assert.True(stale.Count == 0,
            "These files are allowlisted but no longer hold an InputFile — they have been migrated. "
            + "Remove them from the list:" + Environment.NewLine
            + string.Join(Environment.NewLine, stale.Select(s => "  - " + s)));
    }

    // The TAG, not the word: `EventCallback<InputFileChangeEventArgs>` also contains "<InputFile", and a
    // guard that flags a type argument is a guard that gets switched off.
    private static bool HoldsAnInputFile(string razor)
        => Regex.IsMatch(razor, @"<InputFile[\s/>]");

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
