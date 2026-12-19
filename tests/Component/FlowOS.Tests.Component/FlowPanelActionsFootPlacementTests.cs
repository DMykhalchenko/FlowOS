// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #9636 (D52-K1, boards DeskEditOverview / DeskRentRequest / DeskWizard) — from 1024 px the foot of a create/edit form puts
// back/cancel at the left edge of the form column, a secondary key in the middle, the main key at the right edge. WHERE the
// edges are is CSS (the guard below); what the markup owes it is the ORDER — first key first, main key last — for 1, 2 and 3 keys.
public sealed class FlowPanelActionsFootPlacementTests : FlowOSTestContext
{
    private static DockKey Key(string label, DockKeyKind kind = DockKeyKind.Default) =>
        new(label, "check", EventCallback.Factory.Create(new object(), () => { }), kind, true);

    private IReadOnlyList<string> FootLabels(params DockKey[] keys)
    {
        Services.GetRequiredService<ShellDockState>().Enter(new DockContext(EventCallback.Empty, string.Empty, () => { }, string.Empty, Keys: keys));
        return Render<FlowPanelActions>().FindAll(".fpa .ar--foot .ar-key").Select(k => k.GetAttribute("aria-label")!).ToList();
    }

    [Fact]
    public void OneKey_IsTheMainKey_AtTheRight()
    {
        Assert.Equal(["Зберегти"], FootLabels(Key("Зберегти", DockKeyKind.Primary)));
    }

    [Fact]
    public void TwoKeys_CancelFirst_MainLast()
    {
        Assert.Equal(["Скасувати", "Зберегти"], FootLabels(Key("Скасувати"), Key("Зберегти", DockKeyKind.Primary)));
    }

    [Fact]
    public void ThreeKeys_CancelFirst_SecondaryInTheMiddle_MainLast()
    {
        Assert.Equal(["Назад", "Зберегти чернетку", "Далі"], FootLabels(Key("Назад"), Key("Зберегти чернетку"), Key("Далі", DockKeyKind.Primary)));
    }

    [Fact]
    public void AppCss_FromDesktopWidth_PlacesTheFootKeysOnTheEdgesOfTheFormColumn()
    {
        var css = Regex.Replace(File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css")), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
        var media = Regex.Match(css, @"@container wizhost \(min-width: 1164px\) \{\s*\.flow-create-view > \.fpa \.ar--foot \{(?<row>[^}]*)\}\s*\.flow-create-view > \.fpa \.ar--foot \.ar-key \{(?<key>[^}]*)\}");

        Assert.True(media.Success);
        Assert.Contains("justify-content: space-between", media.Groups["row"].Value);
        Assert.Contains("flex: 0 0 auto", media.Groups["key"].Value);
    }

    // #9682 — the practitioner page editor is not a FlowCreatePanel (its own shell), so it states the same edges for itself: its foot, from 1024 px, is
    // space-between with no panel padding, the first key's circle at the left and the last key's at the right.
    [Fact]
    public void PractitionerEditorCss_FromDesktopWidth_PlacesTheFootKeysOnTheEdgesOfTheFormColumn()
    {
        var css = Regex.Replace(File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Practitioner", "ContentHub", "CreatePlatformContentPage.razor.css")), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        Assert.Matches(@"\.ch-editor-shell ::deep \.fpa \.ar--foot \{[^}]*justify-content: space-between", css);
        Assert.Matches(@"\.ch-editor-shell ::deep \.fpa \{[^}]*padding-left: 16px", css);
        Assert.Matches(@"\.ar-key:first-of-type:not\(:last-of-type\) \{[^}]*align-items: flex-start", css);
        Assert.Matches(@"\.ar-key:last-of-type:not\(:first-of-type\) \{[^}]*align-items: flex-end", css);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
        {
            dir = dir.Parent;
        }

        return dir!.FullName;
    }
}
