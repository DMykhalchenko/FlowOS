using System.Text.RegularExpressions;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Web.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #10944 (owner 19.11; D52-K1, D52-K5d, D52-K20; component-canon §4d) — the three rules of a sheet on a phone, pinned in the engine so a call site cannot break them one by one:
//  1. an open sheet hides the app navigation, unless the sheet's own dock keys have taken its place;
//  2. the phone's dock has no plate;
//  3. a sheet's action is a round key of its dock — never a button in the body (RefundSheet is the first call site moved; the audit of the rest is on #10828).
public sealed class FlowSheetDockRulesTests : FlowOSTestContext
{
    private static readonly SheetEntry Entry = new(Guid.NewGuid(), _ => { }, "Sheet", null, null, () => Task.CompletedTask, null);

    private static DockContext OwnKeys() => new(
        OnSave: EventCallback.Empty, SaveLabel: string.Empty, OnClose: () => { }, CloseLabel: string.Empty,
        Keys: [new DockKey("Do", "check", EventCallback.Empty, DockKeyKind.Primary)]);

    [Fact]
    public void ASheetWithoutDockKeys_MarksTheAppNavigationAsHiddenOnAPhone()
    {
        var sheets = Services.GetRequiredService<SheetHostState>();
        var cut = Render<FlowDock>();
        Assert.Empty(cut.FindAll(".dock--under-sheet")); // control: no sheet, the navigation is as before

        cut.InvokeAsync(() => sheets.Upsert(Entry));

        Assert.Equal(2, cut.FindAll(".dock--under-sheet").Count); // the dock and its fade
    }

    [Fact]
    public void ASheetThatBroughtItsOwnDockKeys_LeavesTheDockVisible_ItsKeysAreTheDock()
    {
        var sheets = Services.GetRequiredService<SheetHostState>();
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = Render<FlowDock>();

        cut.InvokeAsync(() =>
        {
            sheets.Upsert(Entry);
            dock.EnterOver(OwnKeys());
        });

        Assert.Empty(cut.FindAll(".dock--under-sheet"));
        Assert.Single(cut.FindAll("[aria-label='Do']"));
    }

    // The review's blocker: a sheet whose keys come from Enter (BookHallSheet, HallRulesSheet, EventDetail) keeps its only action under 600 px.
    [Fact]
    public void ASheetWhoseKeysCameFromEnter_KeepsTheDock_UnderAPhone()
    {
        var sheets = Services.GetRequiredService<SheetHostState>();
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = Render<FlowDock>();

        cut.InvokeAsync(() =>
        {
            sheets.Upsert(Entry);
            dock.Enter(OwnKeys());
        });

        Assert.Empty(cut.FindAll(".dock--under-sheet"));
        Assert.Single(cut.FindAll("[aria-label='Do']"));
    }

    [Fact]
    public void WhenTheSheetCloses_TheNavigationIsNotMarkedAnyMore()
    {
        var sheets = Services.GetRequiredService<SheetHostState>();
        var cut = Render<FlowDock>();
        cut.InvokeAsync(() => sheets.Upsert(Entry));
        Assert.NotEmpty(cut.FindAll(".dock--under-sheet"));

        cut.InvokeAsync(() => sheets.Remove(Entry.Id));

        Assert.Empty(cut.FindAll(".dock--under-sheet"));
    }

    [Fact]
    public void TheHidingRule_AppliesOnAPhoneOnly_AndThePhoneDockHasNoPlate()
    {
        var css = Regex.Replace(File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowDock.razor.css")), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        Assert.Matches(@"@media \(max-width: 599px\)\s*\{\s*\.dock--under-sheet\s*\{\s*display:\s*none;", css);

        var panel = Regex.Replace(File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowSheetPanel.razor.css")), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
        Assert.Matches(@"body:has\(\.dock--under-sheet\)\s+\.fsh-sheet\s*\{[^}]*padding-bottom:\s*calc\(24px \+ env\(safe-area-inset-bottom\)\)", panel); // no dead band where the hidden dock was

        var phoneDock = string.Concat(Regex.Matches(css, @"@media \(max-width: 767px\)\s*\{\s*\.dock\.dock--keys\s*\{([^}]*)\}").Select(m => m.Groups[1].Value));
        foreach (var reset in new[] { "background: transparent", "backdrop-filter: none", "border: 0", "box-shadow: none" })
            Assert.Contains(reset, phoneDock); // D52-K5d: nothing of a plate is drawn on a phone
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir!.FullName;
    }
}

public sealed class RefundSheetDockRuleTests : FlowOSTestContext
{
    [Fact]
    public void TheRefundActionIsTheRoundMainKeyOfTheSheetsDock_NotAButtonInTheBody_AndTheAmountIsNotInItsLabel()
    {
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IHostPaymentClient>());
        var payment = new FlowOS.Modules.Payments.Application.Queries.PaymentDto(
            Guid.NewGuid(), "order-x", Guid.Empty, 35000, "Мобільність", "RefundOwed", DateTimeOffset.UnixEpoch,
            null, null, null, "Ірина Мороз", null, null, null, "booking.cancelled", DateTimeOffset.UnixEpoch, "Charge");

        var cut = Render<RefundSheet>(p => p.Add(c => c.Payment, payment).Add(c => c.TenantId, Guid.NewGuid()).Add(c => c.OnClose, () => { }));

        Assert.Empty(cut.FindAll(".rs-body button")); // the body carries no action
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.True(dock.ContextActive);
        var key = Assert.Single(dock.Current!.Keys!);
        Assert.Equal(DockKeyKind.Primary, key.Kind);
        Assert.Equal(AdminText.Get("Payments.RefundSheet.Key"), key.Label);
        Assert.DoesNotContain("350", key.Label);
    }
}
