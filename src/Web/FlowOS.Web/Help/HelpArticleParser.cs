// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.Help;

/// <summary>
/// Reads one article file: a frontmatter block between two <c>---</c> lines, then an optional markdown intro.
/// The frontmatter is a small, strict subset of YAML (no new dependency for ten files): <c>key: value</c> lines,
/// <c>[a, b]</c> inline lists, and one <c>steps:</c> block of <c>- title: …</c> items with indented <c>key: value</c> lines.
/// Values may be wrapped in double quotes (needed when they hold a colon or a leading bracket, as selectors do).
/// Anything it does not understand throws <see cref="FormatException"/> naming the line — a half-read article would
/// publish a wrong help page without a sound.
/// </summary>
public static class HelpArticleParser
{
    public const int MinSteps = 3;
    public const int MaxSteps = 6;

    private const string Fence = "---";

    public static HelpArticle Parse(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (lines.Length == 0 || lines[0].Trim() != Fence)
            throw new FormatException("help.article.no_frontmatter");

        var close = Array.FindIndex(lines, 1, line => line.Trim() == Fence);
        if (close < 0)
            throw new FormatException("help.article.frontmatter_not_closed");

        var scalars = new Dictionary<string, string>(StringComparer.Ordinal);
        var steps = new List<Dictionary<string, string>>();
        var inSteps = false;

        for (var i = 1; i < close; i++)
        {
            var raw = lines[i];
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            var indented = raw.StartsWith(' ');
            var line = raw.Trim();

            if (!indented)
            {
                inSteps = false;
                var (key, value) = SplitKeyValue(line, i + 1);
                if (key == "steps")
                {
                    if (value.Length != 0)
                        throw Error(i + 1, "steps must be a block of '- title:' items");
                    inSteps = true;
                    continue;
                }

                if (!scalars.TryAdd(key, value))
                    throw Error(i + 1, $"duplicate key '{key}'");
                continue;
            }

            if (!inSteps)
                throw Error(i + 1, "indented line outside 'steps:'");

            if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                steps.Add(new Dictionary<string, string>(StringComparer.Ordinal));
                line = line[2..].TrimStart();
            }

            if (steps.Count == 0)
                throw Error(i + 1, "a step must begin with '- '");

            var (stepKey, stepValue) = SplitKeyValue(line, i + 1);
            if (!steps[^1].TryAdd(stepKey, stepValue))
                throw Error(i + 1, $"duplicate step key '{stepKey}'");
        }

        var intro = string.Join('\n', lines.Skip(close + 1)).Trim();

        var slug = Required(scalars, "slug");
        if (!IsSlug(slug))
            throw new FormatException($"help.article.bad_slug: '{slug}'");

        if (steps.Count is < MinSteps or > MaxSteps)
            throw new FormatException($"help.article.step_count: {steps.Count} (an article has {MinSteps}–{MaxSteps} steps)");

        return new HelpArticle(
            slug,
            Required(scalars, "title"),
            Required(scalars, "description"),
            ParseRole(Required(scalars, "role")),
            Required(scalars, "section"),
            ParseRoute(Required(scalars, "route")),
            ParseMinutes(Required(scalars, "minutes")),
            ParseDate(Required(scalars, "updated")),
            scalars.TryGetValue("related", out var related) ? ParseList(related) : [],
            [.. steps.Select((s, i) => new HelpStep(
                i + 1,
                Required(s, "title"),
                Required(s, "text"),
                Required(s, "selector"),
                s.TryGetValue("route", out var stepRoute) ? ParseRoute(stepRoute) : null,
                s.TryGetValue("at", out var stepAt) ? ParseRoute(stepAt) : null,
                s.TryGetValue("do", out var stepDo) ? stepDo : null))],
            intro,
            scalars.TryGetValue("state", out var state) ? ParseState(state) : null,
            scalars.TryGetValue("overlays", out var overlays) ? [.. ParseList(overlays).Select(ParseState)] : null,
            scalars.TryGetValue("flag", out var flag) ? ParseFlag(flag) : null);
    }

    public static bool IsSlug(string value) =>
        value.Length is > 0 and <= 64 && value.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-') && value[0] != '-' && value[^1] != '-';

    private static (string Key, string Value) SplitKeyValue(string line, int number)
    {
        var colon = line.IndexOf(':');
        if (colon <= 0)
            throw Error(number, "expected 'key: value'");

        var key = line[..colon].Trim();
        var value = line[(colon + 1)..].Trim();
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            value = value[1..^1].Replace("\\\"", "\"", StringComparison.Ordinal);
        return (key, value);
    }

    private static string Required(IReadOnlyDictionary<string, string> map, string key) =>
        map.TryGetValue(key, out var value) && value.Length != 0
            ? value
            : throw new FormatException($"help.article.missing_key: '{key}'");

    // A stand-catalogue state name (`host-membership-consumption`): the same alphabet as a slug. That it names a state that exists is held by a guard test against the catalogue, which this assembly's parser cannot read.
    private static string ParseState(string value) =>
        IsSlug(value) ? value : throw new FormatException($"help.article.bad_state: '{value}' (a stand-catalogue state name)");

    // The name of a release flag. That it names a declared one is held by a guard test; here only the shape, so a mistyped value is not published as «no flag».
    private static string ParseFlag(string value) =>
        value.StartsWith("Release.", StringComparison.Ordinal) && !value.Contains(' ')
            ? value
            : throw new FormatException($"help.article.bad_flag: '{value}' (a release flag name, Release.…)");

    private static HelpRole ParseRole(string value) => value switch
    {
        "learning" => HelpRole.Learning,
        "teaching" => HelpRole.Teaching,
        "space" => HelpRole.Space,
        _ => throw new FormatException($"help.article.bad_role: '{value}' (learning | teaching | space)"),
    };

    private static string ParseRoute(string value) =>
        value.StartsWith('/') && !value.Contains(' ')
            ? value
            : throw new FormatException($"help.article.bad_route: '{value}' (an app path starting with '/')");

    private static int ParseMinutes(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) && minutes > 0
            ? minutes
            : throw new FormatException($"help.article.bad_minutes: '{value}'");

    private static DateOnly ParseDate(string value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : throw new FormatException($"help.article.bad_date: '{value}' (yyyy-MM-dd)");

    private static string[] ParseList(string value)
    {
        if (value.Length < 2 || value[0] != '[' || value[^1] != ']')
            throw new FormatException($"help.article.bad_list: '{value}' (a [a, b] list)");

        return value[1..^1]
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    private static FormatException Error(int line, string message) =>
        new($"help.article.frontmatter line {line}: {message}");
}
