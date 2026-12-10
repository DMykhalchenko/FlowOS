// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// D33-I5 (DEC-300, #7549) — a button with only an icon is named in words ON THE BUTTON. Until this rule an icon announced
/// its own KEY as its name («chevron-up», «remove»), which is no name for a person; the icon is now hidden unless it is given
/// a <c>Label</c>, so an icon-only <c>FlowButton</c> with no <c>AriaLabel</c> is a button a screen reader cannot name.
/// The guard reads every <c>.razor</c> under <c>src/Web</c> and fails on such a button, and on any icon given a key as its label.
/// </summary>
public sealed class IconOnlyButtonNameGuardTests
{
    private static readonly Regex FlowButtonTag = new(@"<FlowButton\b(?<attrs>[^>]*?)/?>", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex IconLabel = new(@"<FlowIcon\b[^>]*?\bLabel=""(?<label>[^""]*)""", RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly string RepoRoot = FindRepoRoot();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }

    private static IEnumerable<string> Pages() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot, "src", "Web"), "*.razor", SearchOption.AllDirectories);

    [Fact]
    public void EveryIconOnlyFlowButton_CarriesAnAriaLabel()
    {
        var offenders = new List<string>();
        var seen = 0;
        foreach (var file in Pages())
        {
            var text = File.ReadAllText(file);
            foreach (Match tag in FlowButtonTag.Matches(text))
            {
                var attrs = tag.Groups["attrs"].Value;
                if (!attrs.Contains("Icon=", StringComparison.Ordinal) || attrs.Contains("Text=", StringComparison.Ordinal))
                {
                    continue;
                }

                seen++;
                if (!attrs.Contains("AriaLabel=", StringComparison.Ordinal))
                {
                    offenders.Add($"{Path.GetRelativePath(RepoRoot, file)}:{text[..tag.Index].Count(c => c == '\n') + 1}");
                }
            }
        }

        Assert.True(seen >= 4, $"the guard saw {seen} icon-only buttons; the pattern no longer matches the markup");
        Assert.True(offenders.Count == 0, "icon-only FlowButton without AriaLabel: " + string.Join(", ", offenders));
    }

    [Fact]
    public void NoIconIsLabelledByItsKey()
    {
        var offenders = new List<string>();
        foreach (var file in Pages())
        {
            foreach (Match m in IconLabel.Matches(File.ReadAllText(file)))
            {
                if (Regex.IsMatch(m.Groups["label"].Value, @"^[a-z][a-z0-9_:-]*$"))
                {
                    offenders.Add($"{Path.GetRelativePath(RepoRoot, file)}: Label=\"{m.Groups["label"].Value}\"");
                }
            }
        }

        Assert.True(offenders.Count == 0, "an icon labelled by a key: " + string.Join(", ", offenders));
    }
}
