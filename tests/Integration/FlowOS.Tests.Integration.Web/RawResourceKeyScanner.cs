using System.Net;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Integration.Web;

// #7784 — finds a RAW resource key in a rendered page: what the person reads when a localizer has no entry and falls back to
// the key itself («EditContent.Blocks» in the admin editor, #7754). It looks at the text a person reads AND at the words a
// screen reader reads (aria-label, title, alt, placeholder); scripts, styles and comments are not text.
//
// The shape is the repo's own: a PascalCase segment followed by one or more `.PascalCase` segments, nothing around it that
// makes it part of a word, an address or a file name. It is deliberately NOT «anything with a dot»: «FlowOS.in.ua»,
// «Node.js» and «ASP.NET» do not match, and the few real false positives go into Allowed, each with a reason.
internal static class RawResourceKeyScanner
{
    // key → why it is not a key. Empty on purpose: add an entry only when a page legitimately prints such a word.
    private static readonly IReadOnlyDictionary<string, string> Allowed = new Dictionary<string, string>(StringComparer.Ordinal);

    private static readonly Regex Scripts = new(@"<(script|style)\b[^>]*>.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Comments = new(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex Attribute = new(@"\b(?:aria-label|title|alt|placeholder)\s*=\s*""([^""]*)""", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Tags = new(@"<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex Key = new(
        @"(?<![\w./@:#=-])[A-Z][a-z][A-Za-z0-9]*(?:\.[A-Z][A-Za-z0-9]*)+(?![\w@])",
        RegexOptions.Compiled);

    public static IReadOnlyList<string> Find(string html)
    {
        var withoutCode = Comments.Replace(Scripts.Replace(html, " "), " ");

        var readable = new List<string>();
        foreach (Match m in Attribute.Matches(withoutCode))
            readable.Add(WebUtility.HtmlDecode(m.Groups[1].Value));
        readable.Add(WebUtility.HtmlDecode(Tags.Replace(withoutCode, " ")));

        return readable
            .SelectMany(text => Key.Matches(text).Select(m => m.Value))
            .Where(key => !Allowed.ContainsKey(key))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
    }
}
