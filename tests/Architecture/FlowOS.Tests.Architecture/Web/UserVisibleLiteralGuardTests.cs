using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #2557 — no user-visible Cyrillic literal in a .razor. Every string a user reads comes from a resource.
//
// This guard exists because the defect is INVISIBLE TO ITS AUTHOR. A Ukrainian literal reads correctly to
// a Ukrainian-speaking author, and the tests were written by the same author, so they asserted the literal.
// Nothing in the loop could see it. It surfaced only when a LOCALIZED string landed beside a hardcoded one
// and the two disagreed out loud: after #2524 localized the dock keys, the sheet read «Close | Book» on the
// dock and «Стежити» · «Вільно 14 з 14» in the body — one screen, two languages, seam down the middle.
//
// So the rule cannot be "remember to localize". It has to be a machine that fails the build, because the
// human who would notice is the one who cannot.
//
// Comments are exempt: they are not read by users, and the code's own reasoning is often clearer in the
// language of the thing it describes («зараз», «Актуальне» — canon terms with no English equivalent).
public sealed class UserVisibleLiteralGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly Regex CyrillicLiteral = new(@"""[^""\n]*[Ѐ-ӿ][^""\n]*""", RegexOptions.Compiled);

    // A quoted literal is only HALF the surface. Copy also sits as RAW TEXT in the markup — a heading, a
    // question, a button's label between its tags — and the first version of this guard could not see any
    // of it. A safety net with a hole the size of the thing it is meant to catch is worse than none: it
    // reports success. (I wrote that hole, having spent the morning saying exactly this about a hook of
    // mine that was mute. The lesson does not stick by being stated.)
    private static readonly Regex CyrillicAnywhere = new(@"[Ѐ-ӿ]", RegexOptions.Compiled);

    // A literal that is genuinely NOT user-visible copy. Each entry is a reason, not a shrug — if you add
    // one, say why the string never reaches a screen.
    private static readonly (string File, string Reason)[] Allowed =
    [
        // A test culture's own name, and CSS/class tokens, are not copy.
        ("Components/Shared/FlowLanguageSwitcher.razor", "the language names ARE the content — «Українська» must read as itself in every locale"),
    ];

    [Fact]
    public void NoUserVisibleCyrillicLiteralInRazor()
    {
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(
            Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Components"), "*.razor", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(Path.Combine(RepoRoot, "src/Web/FlowOS.Web"), file).Replace('\\', '/');
            if (Allowed.Any(a => rel.EndsWith(a.File, StringComparison.Ordinal)))
                continue;

            var lines = File.ReadAllLines(file);
            var inRazorComment = false;
            var inCodeBlock = false;

            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                var trimmed = line.TrimStart();

                if (trimmed.StartsWith("@code", StringComparison.Ordinal))
                    inCodeBlock = true;

                if (trimmed.Contains("@*", StringComparison.Ordinal))
                    inRazorComment = true;
                if (inRazorComment)
                {
                    if (trimmed.Contains("*@", StringComparison.Ordinal))
                        inRazorComment = false;
                    continue;
                }

                if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith('*'))
                    continue;

                // A route is an address, not copy: `/s/{Slug}/шукаю` is the owner's ruling (D52-X63), read in the address bar as itself.
                if (trimmed.StartsWith("@page ", StringComparison.Ordinal))
                    continue;

                foreach (Match m in CyrillicLiteral.Matches(line))
                    offenders.Add($"{rel}:{i + 1}  {m.Value}");

                // Raw markup text. Quoted strings are already reported above, so strip them first and look
                // at what is left — a Cyrillic word standing bare between tags is copy nobody can translate.
                if (inCodeBlock)
                    continue;

                var withoutStrings = Regex.Replace(line, @"""[^""]*""", string.Empty);
                if (CyrillicAnywhere.IsMatch(withoutStrings))
                    offenders.Add($"{rel}:{i + 1}  {line.Trim()}");
            }
        }

        Assert.True(
            offenders.Count == 0,
            "A string a user reads must come from a resource, not a literal. A Ukrainian literal is invisible to "
            + "a Ukrainian-speaking author — and to the tests that author writes — so only a guard can see it "
            + "(#2557). Move it to PublicResource/AdminResource (en + uk) and read it through the localizer.\n"
            + string.Join("\n", offenders));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
