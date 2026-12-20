// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Localization;

/// <summary>
/// DEC-412 (owner 2026-11-16): the language of a public page is in its URL — Ukrainian at the root, unchanged; English under <c>/en/</c> + the same path; no Russian. This is the one
/// place that knows WHICH pages have an English version, how a root path becomes its English one and back, and what a page and the sitemap say about the alternates, so a page and
/// the sitemap cannot disagree (item 5).
/// </summary>
/// <remarks>
/// A page has an English version only where its main text exists in English (item 4): the words FlowOS writes. A page whose text is written by a space or a teacher in Ukrainian
/// (<c>/s/…</c>, <c>/p/…</c>, the guides) has none, and <c>/en/&lt;path&gt;</c> of it answers 301 to the root path. The rule is per page and stated here, never guessed: a new
/// public page is Ukrainian-only until it is added to <see cref="EnglishPaths"/> / <see cref="EnglishPrefixes"/>, which is also what the guard test asks of it.
/// </remarks>
public static class PublicLanguage
{
    public const string English = "en";

    public const string Ukrainian = "uk";

    /// <summary>The path segment of the English version; also the <c>PathBase</c> the middleware gives a request to it, so Blazor's own links, its <c>&lt;base href&gt;</c> and its circuit all live under it.</summary>
    public const string EnglishPrefix = "/en";

    /// <summary>The request item the middleware sets: <see cref="English"/> or <see cref="Ukrainian"/>, only on a path that has both versions.</summary>
    public const string ItemKey = "FlowOS.PublicLanguage";

    /// <summary>The root paths that have an English version, exactly: the landing, the platform pages and the legal texts — words FlowOS writes.</summary>
    public static readonly IReadOnlyList<string> EnglishPaths =
        ["/", "/pricing", "/bring-flowos", "/contacts", "/feedback", "/privacy", "/terms", "/offer", "/refund-policy"];

    /// <summary>The path families that have one: the class catalogue — its headings, counts and opening are FlowOS's words (the classes in it are data).</summary>
    public static readonly IReadOnlyList<string> EnglishPrefixes = ["/classes"];

    public static bool HasEnglish(string rootPath)
    {
        var path = Normalize(rootPath);
        return EnglishPaths.Contains(path, StringComparer.Ordinal)
               || EnglishPrefixes.Any(p => path.Equals(p, StringComparison.Ordinal) || path.StartsWith(p + "/", StringComparison.Ordinal));
    }

    /// <summary>
    /// Splits an incoming path into «English prefix present» and the root path behind it. <c>/en</c> and <c>/en/</c> are the English landing; <c>/english</c> is not a prefix.
    /// </summary>
    public static bool TryStripEnglishPrefix(string path, out string rootPath)
    {
        if (path.Equals(EnglishPrefix, StringComparison.Ordinal) || path.Equals(EnglishPrefix + "/", StringComparison.Ordinal))
        {
            rootPath = "/";
            return true;
        }

        if (path.StartsWith(EnglishPrefix + "/", StringComparison.Ordinal))
        {
            rootPath = path[EnglishPrefix.Length..];
            return true;
        }

        rootPath = path;
        return false;
    }

    /// <summary>The path of a page in a language: the root path for Ukrainian (or a page with no English), <c>/en</c> + the path for English.</summary>
    public static string PathIn(string rootPath, string language)
    {
        var path = Normalize(rootPath);
        return language == English && HasEnglish(path) ? (path == "/" ? EnglishPrefix : EnglishPrefix + path) : path;
    }

    /// <summary>
    /// A link written as an absolute root path (<c>/pricing</c>, <c>/#lp-tools</c>, <c>/classes/kyiv/yoga?x=1</c>), as it should be rendered inside a page in <paramref name="language"/> (DEC-412 item 3, #10495):
    /// to a page with an English version it becomes that version's address, because the URL decides the language and a root path leaves the English page for the Ukrainian one. A page with none
    /// (a space, a teacher, a guide, the app), an external address, an address already under <c>/en</c> and every link in Ukrainian stay as written. Query and fragment are kept.
    /// </summary>
    public static string HrefIn(string href, string language)
    {
        if (language != English || !href.StartsWith('/') || href.StartsWith("//", StringComparison.Ordinal))
            return href;

        var end = href.IndexOfAny(['?', '#']);
        var path = end < 0 ? href : href[..end];
        if (TryStripEnglishPrefix(path, out _) || !HasEnglish(path))
            return href;

        return PathIn(path, language) + (end < 0 ? string.Empty : href[end..]);
    }

    /// <summary>The same for the page being shown: the language is the one of the base address the router lives under, so a page renders its links the same way in the prerender and in the circuit.</summary>
    public static string HrefIn(string href, Microsoft.AspNetCore.Components.NavigationManager navigation) =>
        HrefIn(href, LanguageOf(navigation.BaseUri));

    /// <summary>
    /// What a language version of a page says about its alternates (item 5): <c>uk</c>, <c>en</c> and <c>x-default</c> (= the Ukrainian URL) — each a full URL on <paramref name="origin"/>.
    /// Empty for a page with no English version: it carries no alternate at all. The sitemap writes the same list as <c>xhtml:link</c>, from this method.
    /// </summary>
    public static IReadOnlyList<(string Hreflang, string Url)> Alternates(string origin, string rootPath)
    {
        var path = Normalize(rootPath);
        if (!HasEnglish(path))
            return [];

        var root = origin.TrimEnd('/');
        var ukrainian = root + (path == "/" ? "/" : path);
        return [("uk", ukrainian), ("en", root + PathIn(path, English)), ("x-default", ukrainian)];
    }

    /// <summary>The language a request is in, from the base address the router lives under (<c>https://host/en/</c> or <c>https://host/</c>) — the same in the prerender and in the circuit.</summary>
    public static string LanguageOf(string baseUri) =>
        Uri.TryCreate(baseUri, UriKind.Absolute, out var uri) && uri.AbsolutePath.TrimEnd('/').Equals(EnglishPrefix, StringComparison.Ordinal) ? English : Ukrainian;

    /// <summary>The root path of the page being shown, whatever language it is in: <c>https://host/en/pricing?x=1</c> is <c>/pricing</c>. Query and fragment are not part of it.</summary>
    public static string RootPathOf(Microsoft.AspNetCore.Components.NavigationManager navigation) =>
        Normalize("/" + navigation.ToBaseRelativePath(navigation.Uri).Split('?', '#')[0]);

    /// <summary>Whether a request path is a page a person (or a crawler) asks for, as against an asset or a framework endpoint, which the English prefix serves as they are.</summary>
    public static bool IsPageLike(string rootPath)
    {
        var path = Normalize(rootPath);
        if (path.StartsWith("/_", StringComparison.Ordinal) || path.StartsWith("/culture", StringComparison.Ordinal))
            return false;

        var lastSegment = path[(path.LastIndexOf('/') + 1)..];
        return !lastSegment.Contains('.', StringComparison.Ordinal);
    }

    public static string Normalize(string path)
    {
        if (string.IsNullOrEmpty(path))
            return "/";

        var trimmed = path.Length > 1 ? path.TrimEnd('/') : path;
        return trimmed.StartsWith('/') ? trimmed : "/" + trimmed;
    }
}
