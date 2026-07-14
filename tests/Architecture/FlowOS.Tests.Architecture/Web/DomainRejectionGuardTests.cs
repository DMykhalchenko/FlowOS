using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// A domain rejection nobody named must not kill the page (#2708).
///
/// `InvalidOperationException` with a dot-namespaced key is the SANCTIONED way for a module to say no
/// (AGENTS.md). A Web surface catches the codes its author thought of, one `when (ex.Message == …)` arm at
/// a time — and every invariant the domain adds LATER escapes those arms. On an HTTP path that is safe:
/// `DomainProblemDetailsMiddleware` is a global net. A Blazor circuit never reaches it, so the same throw
/// hits the `<ErrorBoundary>` and takes the page down.
///
/// So the rule is not "catch every code" — nobody can, and the list would rot anyway. The rule is: IF a
/// surface filters on SPECIFIC codes, it must ALSO have an arm that catches EVERY domain code —
/// `when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))`, or a blunt unfiltered catch. Then
/// reachability stops mattering, which is the only way this survives the domain growing.
///
/// Two live instances in one evening prove it is not theoretical: #2648 (an invalid phone number killed
/// /admin/settings — and the localizer already HAD a translated sentence for it) and #2705 (a follow-click
/// tore down the circuit on an outbox serialization throw).
///
/// KNOWN LIMIT, stated rather than hidden: this checks a FILE, not a method. A file whose method A has the
/// general net while method B leaks would pass. It is a first net, not a proof — it catches the shape that
/// actually bit us twice, and it fails loudly on the next surface that adds a filtered chain with no
/// fallback. A method-level check needs a real parser (Roslyn), and is worth doing if this ever passes
/// while a circuit still dies.
/// </summary>
public sealed class DomainRejectionGuardTests
{
    // A filtered arm: `catch (InvalidOperationException ex) when (...)`.
    private static readonly Regex Filtered = new(
        @"catch\s*\(\s*InvalidOperationException[^)]*\)\s*when", RegexOptions.Compiled);

    // A CATCH-EVERY-DOMAIN-CODE arm — the thing that actually closes the hole. Two accepted forms:
    //
    //   catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
    //   catch (InvalidOperationException)                        // unfiltered
    //
    // The first is the BETTER one, and it is what `DomainAction` and the middleware both use: it catches
    // every rejection the domain can make — named or not, today's or next month's — while letting a
    // NullReference or a broken connection bubble. Those are bugs, not refusals, and dressing a bug up as
    // "the domain said no" hides it. The unfiltered form also closes the hole, more bluntly, so it passes.
    private static readonly Regex GeneralNet = new(
        @"catch\s*\(\s*InvalidOperationException(\s+\w+)?\s*\)\s*(?:when\s*\(\s*[\w.]*IsDomainErrorCode|(?!when)[\s\r\n]*\{)",
        RegexOptions.Compiled);

    // A catch-all (`catch (Exception)` / `catch {`) also closes the hole — a surface that swallows
    // everything cannot be killed by a domain code either. Rarer, and blunter, but not a violation.
    private static readonly Regex CatchAll = new(
        @"catch\s*(\(\s*Exception(\s+\w+)?\s*\)\s*(?!when))?[\s\r\n]*\{", RegexOptions.Compiled);

    private static IEnumerable<string> WebSourceFiles()
    {
        var root = FindWebRoot();

        return Directory
            .EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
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
    public void EverySurfaceThatFiltersDomainCodes_AlsoCatchesTheRest()
    {
        var offenders = new List<string>();
        var scanned = 0;

        foreach (var file in WebSourceFiles())
        {
            var text = File.ReadAllText(file);
            if (!Filtered.IsMatch(text)) continue;

            scanned++;

            // The two NETS themselves. Their filtered catch IS the net — `IsDomainErrorCode` is the filter,
            // and it is deliberate: a terminal catch here would swallow the non-domain exceptions the host
            // must still see (a NullReference is a bug, not a rejection, and must not be dressed as one).
            // `DomainProblemDetailsMiddleware` nets the HTTP path; `DomainAction` nets the circuit.
            if (file.EndsWith("DomainProblemDetailsMiddleware.cs", StringComparison.Ordinal)) continue;
            if (file.EndsWith("DomainAction.cs", StringComparison.Ordinal)) continue;

            if (!GeneralNet.IsMatch(text) && !CatchAll.IsMatch(text))
                offenders.Add(Path.GetFileName(file));
        }

        // The assertion that makes the assertion mean something: if the scan finds nothing to check, it is
        // not scanning (the lesson PlatformScopeInvariantTests had to learn — an empty set passes forever).
        Assert.True(scanned > 0, "Found NO Web surface filtering on domain error codes — the scan is not scanning.");

        Assert.True(offenders.Count == 0,
            "These Web surfaces catch SPECIFIC domain error codes but have no arm that catches the REST. "
            + "Any code they did not name — including every invariant the domain adds later — escapes and "
            + "kills the Blazor circuit (#2708, #2648, #2705). Add:\n\n"
            + "    catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))\n\n"
            + "(see FlowOS.Web.Errors.DomainAction — it is the circuit's twin of DomainProblemDetailsMiddleware):\n  - "
            + string.Join("\n  - ", offenders));
    }
}
