// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K6d (owner 07.11): one source of light — top-left — for every component. Every shadow (volume, elevation, on a photo, pressed) is offset down-right (x > 0, y > 0); only the highlight of a neumorphic surface goes up-left. A
// shadow that falls straight down (x = 0, y > 0) is a second light, and the surfaces it shades look lit from above next to the keys that are lit from the corner. Outlines (blur 0), glows (0 0 N) and transparent
// colours are not shadows. Third-party stylesheets under wwwroot/lib are not ours to light.
public sealed class ShadowDirectionCssGuardTests
{
    [Fact]
    public void NoShadowOfTheApp_FallsStraightDownOrToTheWrongSide()
    {
        var web = Path.Combine(Root(), "src", "Web", "FlowOS.Web");
        var sep = Path.DirectorySeparatorChar;
        var offenders = Directory.EnumerateFiles(web, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".css", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}wwwroot{sep}lib{sep}"))
            .SelectMany(f => ShadowDeclaration().Matches(File.ReadAllText(f)).Select(m => (File: Path.GetRelativePath(web, f), Value: m.Groups[2].Value)))
            .SelectMany(d => SplitTopLevel(d.Value).Where(IsOffAxisShadow).Select(s => $"{d.File}: {s}"))
            .ToList();

        Assert.True(offenders.Count == 0, $"Every shadow is offset down-right, x > 0 and y > 0 (D52-K6d); a straight-down shadow takes x = 3/4 y. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void Detector_RefusesAStraightDownShadow_AndAcceptsTheRest()
    {
        Assert.True(IsOffAxisShadow("0 4px 8px rgba(0,0,0,.2)"));                       // the control of the decision
        Assert.True(IsOffAxisShadow("-3px 4px 8px rgba(0,0,0,.2)"));
        Assert.True(IsOffAxisShadow("3px -4px 8px rgba(0,0,0,.2)"));
        Assert.False(IsOffAxisShadow("3px 4px 16px rgba(42,38,32,.14)"));
        Assert.False(IsOffAxisShadow("-2px -2px 6px rgba(255,255,255,.4)"));            // the highlight, up-left
        Assert.False(IsOffAxisShadow("inset 3px 3px 7px rgba(140,120,90,.36)"));
        Assert.False(IsOffAxisShadow("inset -2px -2px 5px rgba(255,255,255,.35)"));
        Assert.False(IsOffAxisShadow("0 0 0 1px rgba(42,38,32,.12)"));                  // an outline
        Assert.False(IsOffAxisShadow("0 0 12px var(--take-glow)"));                     // a glow
        Assert.False(IsOffAxisShadow("0 4px 8px rgba(0,0,0,0)"));                       // transparent
        Assert.True(IsOffAxisShadow("0 12px 32px color-mix(in srgb, var(--sumi) 16%, transparent)"));   // a mix that FADES to transparent is still a shadow
    }

    private static Regex ShadowDeclaration() => new(@"(box-shadow|--shadow-[a-z0-9-]+|--glass-shadow|--[a-z-]*shadow[a-z-]*)\s*:\s*([^;{}]*);", RegexOptions.Compiled);

    private static IEnumerable<string> SplitTopLevel(string value)
    {
        var depth = 0;
        var current = new System.Text.StringBuilder();
        foreach (var ch in value)
        {
            if (ch == '(') depth++;
            if (ch == ')') depth--;
            if (ch == ',' && depth == 0)
            {
                yield return current.ToString().Trim();
                current.Clear();
            }
            else
                current.Append(ch);
        }

        if (current.ToString().Trim().Length > 0)
            yield return current.ToString().Trim();
    }

    private static bool IsOffAxisShadow(string shadow)
    {
        var s = Regex.Replace(shadow.Replace("!important", string.Empty), @"\s+", " ").Trim();
        if (s.StartsWith("inset", StringComparison.Ordinal))
            s = s[5..].Trim();

        var m = Regex.Match(s, @"^(-?\d*\.?\d+)(?:px)?\s+(-?\d*\.?\d+)(?:px)?(?:\s+(-?\d*\.?\d+)(?:px)?)?(?:\s+(-?\d*\.?\d+)(?:px)?)?\s+(.*)$");
        if (!m.Success)
            return false;

        var x = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var y = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        var blur = m.Groups[3].Success ? double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
        var color = m.Groups[5].Value;
        if (blur <= 0 || IsTransparent(color))
            return false;

        return (x <= 0 && y > 0) || (y <= 0 && x > 0);
    }

    private static bool IsTransparent(string color)
    {
        if (color.Trim().Equals("transparent", StringComparison.Ordinal))
            return true;   // exactly transparent — a color-mix(…, transparent) is a colour that fades, not an invisible shadow
        var rgba = Regex.Match(color, @"rgba?\(([^)]*)\)");
        if (!rgba.Success)
            return false;
        var parts = Regex.Split(rgba.Groups[1].Value, @"[,/ ]+").Where(p => p.Length > 0).ToArray();
        return parts.Length >= 4 && double.TryParse(parts[3].TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && a <= 0;
    }

    private static string Root()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir!;
    }
}
