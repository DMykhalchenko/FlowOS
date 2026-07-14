using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// A server-side failure with zero server-side trace cannot be diagnosed (#2751).
///
/// <see cref="FlowOS.Web.Components.Pages.Profile.PractitionerProfilePage"/>'s avatar-upload catch and
/// <c>ProfileGalleryEditBody</c>'s upload/remove catches showed the generic "Сталася неочікувана помилка"
/// message with no <c>ILogger</c> call anywhere on the path. Six hours of live and historical log search
/// for a reported live failure found nothing, because there was genuinely nothing to find — the bug
/// diagnosis was blocked until logging was added by hand, after which the real exception
/// (<c>AmazonS3Exception</c>, unrelated to the "config drift" guess the missing trace forced) surfaced
/// immediately.
///
/// <see cref="FlowOS.Web.Errors.DomainAction"/> was considered and rejected as the fix: its own doc
/// comment explains its narrow catch (<c>InvalidOperationException</c> matching a domain code only) is
/// deliberate, so an unexpected exception like <c>NullReferenceException</c> is NOT dressed up as a
/// routine rejection and stays loud. Extending it to swallow generic exceptions would recreate the exact
/// silent-swallow shape this guard exists to close, just one layer higher — <c>DomainAction</c> stays
/// exempt and narrow on purpose; this guard must never push a caller toward routing an unexpected
/// exception through it. The fix is a log call at the EXISTING catch site, not a new swallow point.
///
/// KNOWN LIMIT, stated rather than hidden (same shape as <see cref="DomainRejectionGuardTests"/>): this
/// checks a FILE, not a catch block. A file that logs somewhere unrelated and shows an unexpected-error
/// message somewhere else would pass. It is a first net for the shape that actually blocked a live
/// diagnosis for six hours, not a proof.
/// </summary>
public sealed class ServerFailureLoggingGuardTests
{
    // A catch block showing the generic "something went wrong, not your fault" message. Two shapes exist
    // in the codebase: the plain `Common.UnexpectedError` localized string most surfaces use, and
    // ProfileGalleryEditBody's own `MessageKind.ServerFailure` distinction (#2487) between a client
    // rejection and a server failure. Either is the guard's concern.
    private static readonly Regex ShowsServerFailureMessage = new(
        @"Common\.UnexpectedError|MessageKind\.ServerFailure|isClientRejection:\s*false", RegexOptions.Compiled);

    // Any ILogger call. Deliberately loose (file-level, not block-level — see the KNOWN LIMIT above): a
    // narrower per-block check needs a real parser (Roslyn) and is worth doing if this ever passes while a
    // failure still has zero trace.
    private static readonly Regex HasLoggerCall = new(@"\bLogger\.\s*Log\w*\s*\(", RegexOptions.Compiled);

    private static IEnumerable<string> WebSourceFiles()
    {
        var root = FindWebRoot();

        return Directory
            .EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".razor.cs", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
    }

    private static string FindWebRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Web", "FlowOS.Web");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate src/Web/FlowOS.Web from the test output directory.");
    }

    [Fact]
    public void SurfacesThatShowAServerFailure_AlsoLogIt()
    {
        var offenders = new List<string>();
        var scanned = 0;

        foreach (var file in WebSourceFiles())
        {
            var text = File.ReadAllText(file);
            if (!ShowsServerFailureMessage.IsMatch(text)) continue;

            scanned++;

            if (!HasLoggerCall.IsMatch(text))
                offenders.Add(Path.GetFileName(file));
        }

        Assert.True(scanned > 0, "Found NO Web surface showing a server-failure message — the scan is not scanning.");

        Assert.True(offenders.Count == 0,
            "These Web surfaces show a generic \"something went wrong\" message on an unexpected failure but "
            + "never call ILogger — a real server-side failure on these paths leaves ZERO trace, exactly the "
            + "gap that blocked #2751's diagnosis for six hours (#2751, #2756). Inject `ILogger<T>` and log "
            + "the exception at the existing catch site — do NOT route it through FlowOS.Web.Errors.DomainAction, "
            + "which deliberately does not catch generic exceptions:\n  - "
            + string.Join("\n  - ", offenders));
    }
}
