// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Integration.Web;

// #7784, widened by #7821 — finds a RAW resource key in a rendered page: what the person reads when a localizer has no entry
// and falls back to the key itself («EditContent.Blocks» in the admin editor, #7754; «payment.order_id_exists» on the
// booking page, #7759). It reads what a visitor reads — every text node except script/style/template/comments — and what a
// screen reader reads: title, aria-label, aria-description, placeholder, alt, the value of a button, the content of
// <meta name="description"> and of og:* — plus the <title>.
//
// THREE detectors, because no one of them is both precise and complete:
//  · RESX NAME — the token is the name of a key in some *.resx. Exact: a visitor's text is never, by accident, a key name.
//    It is the only one that sees a key with no dot («NameRequired») or a dotted one with lowercase parts
//    («Email.privacy.export_ready.Cta»). Needs the catalog; without one it does not run.
//  · PASCAL SHAPE — a key the resx does not hold: `Home.Hero.Title`. A capitalised word, then one or more `.Pascal` parts.
//    Deliberately NOT «anything with a dot»: «FlowOS.in.ua», «Node.js» and «ASP.NET» do not match.
//  · DOMAIN-CODE SHAPE — the code a domain refusal carries: lowercase parts, at least one `_`, joined by dots —
//    `schedule.slot_already_started`, `payment.order_id_exists`. That is the shape of #7759, and the Pascal shape does not
//    see it. «my_file.pdf» (an underscore in the FIRST part) and «flowos.in.ua» (no underscore) do not match.
//
// A real word that happens to look like a key goes into Allowed, with the reason.
internal static class RawResourceKeyScanner
{
    // token → why it is not a key. Empty on purpose: add an entry only when a page legitimately prints such a word, or — with
    // a link to the bug — while a live leak waits for its fix (#7821: a leak found by the sweep is filed, not fixed here).
    private static readonly IReadOnlyDictionary<string, string> Allowed = new Dictionary<string, string>(StringComparer.Ordinal);

    private static readonly Regex Comments = new(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.Compiled);

    // A tag (with its attribute text) or a run of text. Attribute values may hold a «>» inside quotes.
    private static readonly Regex Piece = new(
        """<(?<close>/)?(?<name>[A-Za-z][\w:-]*)(?<attrs>(?:"[^"]*"|'[^']*'|[^'">])*)>|(?<text>[^<]+)""",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex Attribute = new(
        """(?<n>[\w:.-]+)\s*=\s*(?:"(?<v>[^"]*)"|'(?<v2>[^']*)')""", RegexOptions.Compiled);

    private static readonly Regex Token = new(@"[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)*", RegexOptions.Compiled);

    private static readonly Regex PascalShape = new(@"^[A-Z][a-z][A-Za-z0-9]*(?:\.[A-Z][A-Za-z0-9]*)+$", RegexOptions.Compiled);

    private static readonly Regex DomainCodeShape = new(@"^[a-z][a-z0-9]*(?:\.[a-z][a-z0-9_]*)+$", RegexOptions.Compiled);

    private static readonly HashSet<string> Skipped = new(StringComparer.OrdinalIgnoreCase) { "script", "style", "template" };

    private static readonly HashSet<string> VoidTags = new(StringComparer.OrdinalIgnoreCase)
        { "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr" };

    private static readonly HashSet<string> ReadAttributes = new(StringComparer.OrdinalIgnoreCase)
        { "title", "aria-label", "aria-description", "placeholder", "alt" };

    public static IReadOnlyList<string> Find(string html)
        => Scan(html, catalog: null).Select(f => f.Token).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

    public static IReadOnlyList<KeyFinding> Scan(string html, ResourceKeyCatalog? catalog)
    {
        var findings = new List<KeyFinding>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var open = new Stack<string>();
        string? skipping = null;

        void Look(string raw, string where)
        {
            var text = WebUtility.HtmlDecode(raw);
            foreach (Match m in Token.Matches(text))
            {
                if (!Boundary(text, m)) continue;
                var detector = Detect(m.Value, catalog);
                if (detector is null || Allowed.ContainsKey(m.Value)) continue;
                if (!seen.Add(m.Value + '\0' + where)) continue;
                findings.Add(new KeyFinding(m.Value, detector, where, ContextAround(text, m)));
            }
        }

        foreach (Match piece in Piece.Matches(Comments.Replace(html, " ")))
        {
            if (piece.Groups["text"].Success)
            {
                if (skipping is null && piece.Groups["text"].Value.Trim().Length > 0)
                    Look(piece.Groups["text"].Value, open.TryPeek(out var inside) ? (inside == "title" ? "<title>" : $"text in <{inside}>") : "text");
                continue;
            }

            var name = piece.Groups["name"].Value.ToLowerInvariant();
            if (piece.Groups["close"].Success)
            {
                if (skipping == name) skipping = null;
                else if (skipping is null && open.TryPeek(out var top) && top == name) open.Pop();
                continue;
            }

            var attrs = piece.Groups["attrs"].Value;
            var selfClosed = attrs.TrimEnd().EndsWith('/');
            if (skipping is not null) continue;
            if (Skipped.Contains(name) && !selfClosed) { skipping = name; continue; }

            LookAtAttributes(name, attrs, Look);
            if (!VoidTags.Contains(name) && !selfClosed) open.Push(name);
        }

        return findings;
    }

    // The attributes a person or a screen reader reads: the named ones on any tag, the value of a button, and the content of
    // the description and Open Graph metas.
    private static void LookAtAttributes(string tag, string attrs, Action<string, string> look)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match a in Attribute.Matches(attrs))
            map[a.Groups["n"].Value] = a.Groups["v"].Success ? a.Groups["v"].Value : a.Groups["v2"].Value;

        foreach (var (attr, value) in map)
            if (ReadAttributes.Contains(attr))
                look(value, $"<{tag} {attr}>");

        var isButton = tag == "button" || (tag == "input" && map.TryGetValue("type", out var type)
            && type is "button" or "submit" or "reset");
        if (isButton && map.TryGetValue("value", out var buttonValue))
            look(buttonValue, $"<{tag} value>");

        if (tag == "meta" && map.TryGetValue("content", out var content)
            && ((map.TryGetValue("name", out var n) && n.Equals("description", StringComparison.OrdinalIgnoreCase))
                || (map.TryGetValue("property", out var p) && p.StartsWith("og:", StringComparison.OrdinalIgnoreCase))))
            look(content, $"<meta {(map.TryGetValue("name", out var mn) ? mn : map["property"])}>");
    }

    private static string? Detect(string token, ResourceKeyCatalog? catalog)
    {
        if (catalog is not null && catalog.Contains(token))
            return "resx name";
        if (PascalShape.IsMatch(token))
            return "pascal shape";
        if (token.Contains('_') && DomainCodeShape.IsMatch(token))
            return "domain-code shape";
        return null;
    }

    // Nothing around the token that makes it part of an address, a path, a mention or a file name.
    private static bool Boundary(string text, Match m)
    {
        if (m.Index > 0 && "/@:#=-.".Contains(text[m.Index - 1])) return false;
        var end = m.Index + m.Length;
        return end >= text.Length || text[end] != '@';
    }

    private static string ContextAround(string text, Match m)
    {
        var from = Math.Max(0, m.Index - 40);
        var to = Math.Min(text.Length, m.Index + m.Length + 40);
        return Regex.Replace(text[from..to], @"\s+", " ").Trim();
    }
}
