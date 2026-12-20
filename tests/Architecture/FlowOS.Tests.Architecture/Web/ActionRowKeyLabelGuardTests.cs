// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// D52-K1 (#9494, owner 04.11): every key of <c>ActionRow</c> draws a visible label — the main key too — and WCAG 2.5.3 «Label in Name» holds: the accessible name (<c>DockKey.Label</c>)
/// contains the word the key draws (<c>DockKey.VisibleLabel</c>), so a spoken «press Propose» finds «Propose a collaboration». Two things are checked: the row draws the label span for every
/// kind of key (no condition around it), and every call site that passes a <c>VisibleLabel</c> from the resources passes one its <c>Label</c> contains, in every culture.
/// </summary>
public sealed class ActionRowKeyLabelGuardTests
{
    private const string Row = "src/Web/FlowOS.Web.UI/Components/Shared/ActionRow.razor";
    private const string Resources = "src/Web/FlowOS.Web.UI/Resources/Localization";

    private static readonly Regex Pair = new(
        @"new\s+DockKey\(\s*(?<lres>\w+)\[""(?<lkey>[^""]+)""\]\.Value[^;]*?VisibleLabel:\s*(?<vres>\w+)\[""(?<vkey>[^""]+)""\]\.Value",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex BlockComments = new(@"@\*.*?\*@|<!--.*?-->", RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly string Root = FindRepoRoot();

    [Fact]
    public void TheRow_DrawsTheLabelSpanForEveryKindOfKey_WithNoConditionAroundIt()
    {
        var markup = BlockComments.Replace(File.ReadAllText(Path.Combine(Root, Row)), string.Empty);
        var body = markup[..markup.IndexOf("@code", StringComparison.Ordinal)];

        var label = body.IndexOf("class=\"ar-label\"", StringComparison.Ordinal);
        Assert.True(label > 0, "ActionRow no longer draws `.ar-label` — every key, the main one too, carries a visible label (D52-K1, #9494)");
        var beforeLabel = body[body.IndexOf("@foreach", StringComparison.Ordinal)..label];
        Assert.DoesNotContain("@if", beforeLabel);
    }

    [Fact]
    public void EveryVisibleLabelPassedFromTheResources_IsContainedInItsFullLabel_InEveryCulture()
    {
        var resources = LoadResources();
        var offenders = new List<string>();
        var sites = 0;

        foreach (var file in SourceFiles())
        {
            foreach (var site in FindSites(File.ReadAllText(file)))
            {
                sites++;
                offenders.AddRange(Check(site, resources).Select(m => $"{Path.GetRelativePath(Root, file).Replace('\\', '/')}: {m}"));
            }
        }

        Assert.True(sites > 0, "no DockKey passes a VisibleLabel — the scan found nothing to check");
        Assert.True(offenders.Count == 0,
            $"WCAG 2.5.3 «Label in Name» (D52-K1, #9494): a key's full Label must contain the VisibleLabel it draws. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TheCheck_CanAnswerNo_AndCanAnswerYes()
    {
        var resources = new Dictionary<string, Dictionary<string, string>>
        {
            ["AdminResource"] = new() { ["K.Full"] = "Propose a collaboration", ["K.Short"] = "Propose", ["K.Other"] = "Save" },
            ["AdminResource.uk"] = new() { ["K.Full"] = "Запропонувати співпрацю", ["K.Short"] = "Запропонувати", ["K.Other"] = "Зберегти" },
        };

        var good = FindSites("keys.Add(new DockKey(Admin[\"K.Full\"].Value, \"check\", OnClick, DockKeyKind.Primary, VisibleLabel: Admin[\"K.Short\"].Value));");
        var bad = FindSites("keys.Add(new DockKey(Admin[\"K.Full\"].Value, \"check\", OnClick, DockKeyKind.Primary, VisibleLabel: Admin[\"K.Other\"].Value));");

        Assert.Single(good);
        Assert.Single(bad);
        Assert.Empty(Check(good[0], resources));
        Assert.Equal(2, Check(bad[0], resources).Count);
        Assert.Empty(FindSites("new DockKey(Admin[\"K.Full\"].Value, \"check\", OnClick)"));
    }

    private static List<(string LabelKey, string VisibleKey)> FindSites(string text) =>
        [.. Pair.Matches(BlockComments.Replace(text, string.Empty)).Select(m => (m.Groups["lkey"].Value, m.Groups["vkey"].Value))];

    private static List<string> Check((string LabelKey, string VisibleKey) site, Dictionary<string, Dictionary<string, string>> resources)
    {
        var problems = new List<string>();
        foreach (var (name, values) in resources.Where(r => r.Value.ContainsKey(site.LabelKey) || r.Value.ContainsKey(site.VisibleKey)))
        {
            if (!values.TryGetValue(site.LabelKey, out var label) || !values.TryGetValue(site.VisibleKey, out var visible))
            {
                problems.Add($"{name}: '{site.LabelKey}' and '{site.VisibleKey}' are not both in this resource");
                continue;
            }

            if (string.IsNullOrWhiteSpace(visible) || !label.Contains(visible, StringComparison.OrdinalIgnoreCase))
                problems.Add($"{name}: Label '{label}' does not contain VisibleLabel '{visible}'");
        }

        return problems;
    }

    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(Root, "src", "Web", "FlowOS.Web"), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    private static Dictionary<string, Dictionary<string, string>> LoadResources() =>
        Directory.EnumerateFiles(Path.Combine(Root, Resources), "*.resx").ToDictionary(
            f => Path.GetFileNameWithoutExtension(f),
            f => XDocument.Load(f).Root!.Elements("data")
                .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? string.Empty));

    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        return dir ?? throw new InvalidOperationException("FlowOS.sln not found above the test binaries");
    }
}
