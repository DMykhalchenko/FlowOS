// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

/// <summary>
/// Reads a scenario file in the frontmatter format of a help article — <c>key: value</c> lines, <c>[a, b]</c> lists and one <c>steps:</c> block of <c>- id: …</c> items with indented <c>key: value</c> lines — but is not strict about
/// KEYS: a key it does not know (a title, a caption, a note for whoever reads the file) is skipped, so the file may carry what only its owner reads. A line that is not <c>key: value</c> at all, an action it does not know and a missing
/// <c>route</c> or <c>state</c> are refused, naming the line.
/// Known keys — top level: <c>route</c>, <c>state</c>, <c>overlays</c>, <c>role</c> (learning | teaching | space, default teaching), <c>name</c>; per step: <c>id</c>, <c>do</c>.
/// </summary>
public static class ClipScenarioParser
{
    public static ClipScenario Parse(string text, string fallbackName)
    {
        var scalars = new Dictionary<string, string>(StringComparer.Ordinal);
        var steps = new List<Dictionary<string, string>>();
        var inSteps = false;

        var lines = text.Replace("\r\n", "\n").Split('\n');
        var start = lines.Length > 0 && lines[0].Trim() == "---" ? 1 : 0;
        var end = start == 1 ? Array.FindIndex(lines, 1, l => l.Trim() == "---") : lines.Length;
        if (end < 0)
            end = lines.Length;

        for (var i = start; i < end; i++)
        {
            var raw = lines[i];
            if (string.IsNullOrWhiteSpace(raw) || raw.TrimStart().StartsWith('#'))
                continue;

            var line = raw.Trim();
            if (!raw.StartsWith(' '))
            {
                var (key, value) = Split(line, i + 1);
                inSteps = key == "steps";
                if (!inSteps)
                    scalars[key] = value;
                continue;
            }

            if (!inSteps)
                throw Error(i + 1, "an indented line outside 'steps:'");

            if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                steps.Add(new Dictionary<string, string>(StringComparer.Ordinal));
                line = line[2..].TrimStart();
            }

            if (steps.Count == 0)
                throw Error(i + 1, "a step must begin with '- '");

            var (stepKey, stepValue) = Split(line, i + 1);
            steps[^1][stepKey] = stepValue;
        }

        var route = Required(scalars, "route");
        if (!route.StartsWith('/') || route.Contains(' '))
            throw new FormatException($"clip.bad_route: '{route}' (a path of the stand, starting with '/')");

        var name = scalars.TryGetValue("name", out var named) && named.Length != 0 ? named : fallbackName;
        if (!FlowOS.Web.Help.HelpArticleParser.IsSlug(name))
            throw new FormatException($"clip.bad_name: '{name}' (lowercase letters, digits and '-', for a folder name)");

        return new ClipScenario(
            name,
            route,
            Required(scalars, "state"),
            scalars.TryGetValue("overlays", out var overlays) ? List(overlays) : [],
            scalars.TryGetValue("role", out var role) && role == "learning",
            [.. steps.Select((s, i) => new ClipStep(
                s.TryGetValue("id", out var id) && id.Length != 0 ? id : (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                s.TryGetValue("do", out var actions) ? [.. ClipAction.Split(actions).Select(ClipAction.Parse)] : []))]);
    }

    private static (string Key, string Value) Split(string line, int number)
    {
        var colon = line.IndexOf(':');
        if (colon <= 0)
            throw Error(number, "expected 'key: value'");

        var value = line[(colon + 1)..].Trim();
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            value = value[1..^1].Replace("\\\"", "\"", StringComparison.Ordinal);
        return (line[..colon].Trim(), value);
    }

    private static string Required(IReadOnlyDictionary<string, string> map, string key) =>
        map.TryGetValue(key, out var value) && value.Length != 0 ? value : throw new FormatException($"clip.missing_key: '{key}'");

    private static string[] List(string value) =>
        value.Length >= 2 && value[0] == '[' && value[^1] == ']'
            ? value[1..^1].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            : throw new FormatException($"clip.bad_list: '{value}' (a [a, b] list)");

    private static FormatException Error(int line, string message) => new($"clip.scenario line {line}: {message}");
}
