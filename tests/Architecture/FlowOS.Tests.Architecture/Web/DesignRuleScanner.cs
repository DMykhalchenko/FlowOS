using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Counts violations of eight design rules in one stylesheet. Comments are stripped first —
/// prose about a rule is not a breach of it (same narrowing as <c>TokenAllowlistGuardTests</c>).
/// Custom-property DEFINITIONS (<c>--x: …</c>) are the tokens themselves and are never counted
/// as a use of a literal.
/// </summary>
internal static class DesignRuleScanner
{
    private static readonly Regex Comments =
        new(@"/\*.*?\*/", RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex Rule =
        new(@"(?<sel>[^{}]+)\{(?<body>[^{}]*)\}", RegexOptions.Compiled);

    private static readonly Regex Outline =
        new(@"^outline\s*:\s*(none|0)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // A ring written by hand instead of `outline: var(--focus-ring)` (D41-F1, DEC-333).
    private static readonly Regex OwnTakeRing =
        new(@"^outline\s*:\s*\d+px\s+solid\s+var\(--take(-ink)?\)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex NotAllowed =
        new(@"^cursor\s*:\s*not-allowed\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex Bezier =
        new(@"cubic-bezier\(", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ColorLiteral =
        new(@"#[0-9a-fA-F]{3,8}\b|\brgba?\(|\bhsla?\(", RegexOptions.Compiled);

    private static readonly Regex MotionProperty =
        new(@"^(transition|animation)\b[a-z-]*\s*:", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // The CSS keywords for a curve. `var(--ease-out)` is the token and is never counted: the keyword must not follow a `-`.
    private static readonly Regex EaseKeyword =
        new(@"(?<![-\w])ease(-in|-out|-in-out)?(?![-\w(])", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // A time literal: .2s, 0.12s, 150ms, 1.4s. A `var(--dur-*)` has none; `calc(` around a token is not matched either.
    private static readonly Regex TimeLiteral =
        new(@"(?<![-\w.])\d*\.?\d+(ms|s)(?![-\w])", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    internal sealed record Counts(
        int NotAllowed,
        int OutlineNoFocusVisible,
        int BezierOutsideEase,
        int ColorLiterals,
        int EaseKeywords = 0,
        int MotionTimeLiterals = 0,
        int OutlineNoneTotal = 0,
        int OwnTakeRings = 0);

    internal static Counts Scan(string css)
    {
        var text = Comments.Replace(css, string.Empty);
        int notAllowed = 0, outline = 0, bezier = 0, color = 0, easeKeyword = 0, timeLiteral = 0, outlineTotal = 0, ownRing = 0;

        foreach (Match rule in Rule.Matches(text))
        {
            var selector = rule.Groups["sel"].Value;
            foreach (var raw in rule.Groups["body"].Value.Split(';'))
            {
                var decl = raw.Trim();
                if (decl.Length == 0)
                    continue;

                if (NotAllowed.IsMatch(decl))
                    notAllowed++;

                if (Outline.IsMatch(decl))
                    outlineTotal++;

                if (OwnTakeRing.IsMatch(decl))
                    ownRing++;

                if (Outline.IsMatch(decl) && !selector.Contains(":focus-visible", StringComparison.Ordinal))
                    outline++;

                var isCustomProperty = decl.StartsWith("--", StringComparison.Ordinal);
                var isEaseToken = decl.StartsWith("--ease", StringComparison.Ordinal);

                if (!isEaseToken)
                    bezier += Bezier.Matches(decl).Count;

                if (!isCustomProperty && !decl.Contains("url(", StringComparison.OrdinalIgnoreCase))
                    color += ColorLiteral.Matches(decl).Count;

                if (MotionProperty.IsMatch(decl))
                {
                    easeKeyword += EaseKeyword.Matches(decl).Count;
                    timeLiteral += TimeLiteral.Matches(decl).Count;
                }
            }
        }

        return new Counts(notAllowed, outline, bezier, color, easeKeyword, timeLiteral, outlineTotal, ownRing);
    }
}
