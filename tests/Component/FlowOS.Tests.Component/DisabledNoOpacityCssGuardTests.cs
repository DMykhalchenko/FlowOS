// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D41-S4 (DEC-333, #8472) — a disabled control is a dashed border, muted ink and the reason in words, never `opacity` on the
// whole control. This is a source guard over every stylesheet under src/Web: nothing in a component test can render each
// disabled state, so the scan is what stops the retired rule coming back.
public sealed class DisabledNoOpacityCssGuardTests
{
    private static readonly Regex Rule = new(@"([^{}]+)\{([^{}]*)\}", RegexOptions.Compiled);
    private static readonly Regex DisabledSelector = new(@":disabled|\[disabled|\.disabled|aria-disabled|-disabled", RegexOptions.Compiled);
    private static readonly Regex SetsOpacity = new(@"(^|;|\s)opacity\s*:", RegexOptions.Compiled);

    [Fact]
    public void NoDisabledRule_SetsOpacity()
    {
        var offenders = Declarations()
            .Where(d => DisabledSelector.IsMatch(d.Selector) && SetsOpacity.IsMatch(d.Body))
            .Select(d => $"{d.File}: {string.Join(' ', d.Selector.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))}")
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void TheScan_SeesDisabledRules_AndRulesThatSetOpacity()
    {
        // The instrument has to be able to answer "yes": without both halves, an empty offender list could mean the scan found nothing.
        var all = Declarations().ToList();

        Assert.Contains(all, d => DisabledSelector.IsMatch(d.Selector));
        Assert.Contains(all, d => SetsOpacity.IsMatch(d.Body));
        Assert.Contains(all, d => DisabledSelector.IsMatch(d.Selector) && d.Body.Contains("--disabled-border", StringComparison.Ordinal));
    }

    private static IEnumerable<(string File, string Selector, string Body)> Declarations()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        var web = Path.Combine(dir!, "src", "Web");
        var sep = Path.DirectorySeparatorChar;
        foreach (var file in Directory.EnumerateFiles(web, "*.css", SearchOption.AllDirectories))
        {
            if (file.Contains($"{sep}obj{sep}") || file.Contains($"{sep}bin{sep}"))
                continue;

            var css = Regex.Replace(File.ReadAllText(file), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
            foreach (Match m in Rule.Matches(css))
                yield return (Path.GetRelativePath(dir!, file), m.Groups[1].Value, m.Groups[2].Value);
        }
    }
}
