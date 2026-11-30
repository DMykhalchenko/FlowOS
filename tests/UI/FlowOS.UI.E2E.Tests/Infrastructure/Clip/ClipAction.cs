// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

public enum ClipActionKind
{
    Click,
    Fill,
    Key,
    Scroll,
    Pause,
    Goto,
}

/// <summary>One action of a step. <see cref="Target"/> is a selector (click, fill, scroll into view), a key name, or a path (goto); <see cref="Text"/> is what a fill types; <see cref="Number"/> is a pause in milliseconds or a wheel scroll in pixels.</summary>
public sealed record ClipAction(ClipActionKind Kind, string? Target = null, string? Text = null, bool Optional = false, int? Number = null)
{
    public const string Separator = " ;; ";

    /// <summary>Reads one action: <c>click SEL</c>, <c>?click SEL</c>, <c>fill SEL = text</c>, <c>key NAME</c>, <c>scroll SEL</c> or <c>scroll PIXELS</c>, <c>pause MS</c>, <c>goto /path</c>.</summary>
    public static ClipAction Parse(string raw)
    {
        var optional = raw.StartsWith('?');
        var text = (optional ? raw[1..] : raw).Trim();
        var space = text.IndexOf(' ');
        var verb = space < 0 ? text : text[..space];
        var rest = space < 0 ? string.Empty : text[(space + 1)..].Trim();

        if (optional && verb != "click")
            throw new FormatException($"clip.bad_action: '{raw}' (only click may be optional)");

        return verb switch
        {
            "click" => new ClipAction(ClipActionKind.Click, Required(rest, raw), Optional: optional),
            "fill" => ParseFill(rest, raw),
            "key" => new ClipAction(ClipActionKind.Key, Required(rest, raw)),
            "scroll" => int.TryParse(Required(rest, raw), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var pixels)
                ? new ClipAction(ClipActionKind.Scroll, Number: pixels)
                : new ClipAction(ClipActionKind.Scroll, rest),
            "pause" => int.TryParse(rest, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ms) && ms > 0
                ? new ClipAction(ClipActionKind.Pause, Number: ms)
                : throw new FormatException($"clip.bad_action: '{raw}' (pause takes milliseconds)"),
            "goto" => rest.StartsWith('/') && !rest.Contains(' ')
                ? new ClipAction(ClipActionKind.Goto, rest)
                : throw new FormatException($"clip.bad_action: '{raw}' (goto takes a path of the stand, starting with '/')"),
            _ => throw new FormatException($"clip.bad_action: '{raw}' (click | ?click | fill | key | scroll | pause | goto)"),
        };
    }

    public static IReadOnlyList<string> Split(string actions) =>
        [.. actions.Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private static ClipAction ParseFill(string rest, string raw)
    {
        var parts = rest.Split(" = ", 2);
        return parts.Length == 2 && parts[0].Length != 0
            ? new ClipAction(ClipActionKind.Fill, parts[0].Trim(), parts[1])
            : throw new FormatException($"clip.bad_action: '{raw}' (fill SELECTOR = text)");
    }

    private static string Required(string value, string raw) =>
        value.Length != 0 ? value : throw new FormatException($"clip.bad_action: '{raw}' (the action needs an argument)");
}
