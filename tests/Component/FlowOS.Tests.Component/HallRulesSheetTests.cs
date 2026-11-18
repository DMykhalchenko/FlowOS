// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Leasing;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #8392 layer 7/8 — the row «Правила оренди» on /practitioner/venues and its sheet (boards HallRules, HallEvening, HallRulesPrice): the studio's ONE row of rules,
// edited once for every hall. A save writes the studio row (HallId null) and keeps what the sheet does not edit.
public sealed class HallRulesSheetTests : FlowOSTestContext
{
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly IHostCalendarClient _client = Substitute.For<IHostCalendarClient>();
    private readonly IRentalTermsClient _terms = Substitute.For<IRentalTermsClient>();

    public HallRulesSheetTests()
    {
        Services.AddSingleton(_client);
        Services.AddSingleton(_terms);
        Services.AddScoped<PremisesWizardSession>();
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([new HallView(Guid.NewGuid(), "Annex", 20, null, null)]);
        _terms.SaveAsync(Arg.Any<TenantId>(), Arg.Any<RentalTermsForm>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(FromForm(call.Arg<RentalTermsForm>())));
    }

    private static RentalTermsDto Row(string confirmation = "Manual", int minimum = 60) => new(
        null, true, 30_000, 40_000, new TimeOnly(18, 0), 22 * 60, false, confirmation, 24, [], [], false, minimum, true);

    private static RentalTermsDto FromForm(RentalTermsForm f) => new(
        f.HallId, true, f.HourPriceKopecks, f.EveningPriceKopecks, f.EveningFrom, f.EveningToMinutes, f.WeekendAllDayEvening, f.Confirmation,
        f.FreeCancelHours, f.FreeForActorIds, f.Hours, f.IsRentable, f.MinimumMinutes, f.OwnScheduleWins);

    private IRenderedComponent<VenuesPage> RenderPage()
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "Host"), new(FlowClaimTypes.TenantIdSnakeCase, _tenant.ToString()) };
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))));

        return Render<VenuesPage>(p => p.AddCascadingValue(authState));
    }

    private void GivenRow(RentalTermsDto? row) =>
        _terms.GetAsync(Arg.Any<TenantId>(), null, Arg.Any<CancellationToken>()).Returns(row);

    private RentalTermsForm SavedForm() => _terms.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == nameof(IRentalTermsClient.SaveAsync))
        .Select(c => (RentalTermsForm)c.GetArguments()[1]!)
        .Single();

    [Fact]
    public void WithARow_ThePageSaysItsRules_UnderTheList()
    {
        GivenRow(Row(minimum: 60));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("manual · from 1 h", cut.Find(".ven-rules").TextContent));
    }

    [Fact]
    public void WithNoRow_ThePageHasNoRulesRow()
    {
        GivenRow(null);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ven-card")));
        Assert.Empty(cut.FindAll(".ven-rules"));
    }

    [Fact]
    public void TheRulesQuery_OpensTheSheet_AndAClosedPageHasNone()
    {
        GivenRow(Row());
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ven-rules")));
        Assert.Empty(cut.FindAll(".hrs-sheet"));

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.InvokeAsync(() => nav.NavigateTo(nav.GetUriWithQueryParameter("rules", "1")));

        cut.WaitForAssertion(() => Assert.Contains("Rental rules", cut.Find(".hrs-title").TextContent));
    }

    [Fact]
    public void TheRulesQuery_WithNoRow_OpensNothing()
    {
        GivenRow(null);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ven-card")));

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.InvokeAsync(() => nav.NavigateTo(nav.GetUriWithQueryParameter("rules", "1")));

        Assert.Empty(cut.FindAll(".hrs-sheet"));
    }

    [Fact]
    public void Save_WritesTheStudioRow_KeepingWhatTheSheetDoesNotEdit()
    {
        GivenRow(Row());
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".ven-rules"));
        cut.Find(".ven-rules").Click();

        cut.Find("button.ar-key[aria-label='Save']").Click();

        var form = SavedForm();
        Assert.Null(form.HallId);
        Assert.False(form.IsRentable);
        Assert.Equal(30_000, form.HourPriceKopecks);
        Assert.Equal(40_000, form.EveningPriceKopecks);
        Assert.Equal("Manual", form.Confirmation);
        Assert.Equal(60, form.MinimumMinutes);
        Assert.True(form.OwnScheduleWins);
    }

    [Fact]
    public void TheConfirmationSegment_AndTheOwnScheduleSwitch_AreWhatIsSaved()
    {
        GivenRow(Row());
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".ven-rules"));
        cut.Find(".ven-rules").Click();

        cut.FindAll("button[role='radio']").Single(b => b.TextContent.Trim() == "Automatic").Click();
        cut.Find("button[name='rules-own-schedule']").Click();
        cut.Find("button.ar-key[aria-label='Save']").Click();

        var form = SavedForm();
        Assert.Equal("Auto", form.Confirmation);
        Assert.False(form.OwnScheduleWins);
    }

    [Fact]
    public void TheHourPrice_IsEditedInItsOwnSheet_InWholeHryvnias_AndSavedInKopecks()
    {
        GivenRow(Row());
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".ven-rules"));
        cut.Find(".ven-rules").Click();
        cut.Find("button[name='rules-hour']").Click();

        Assert.Equal("300", cut.Find("input[name='rules-hour-price']").GetAttribute("value"));
        cut.Find("input[name='rules-hour-price']").Input("350");
        cut.Find("button.ar-key[aria-label='Save']").Click();

        Assert.Equal(35_000, SavedForm().HourPriceKopecks);
        Assert.Empty(cut.FindAll("input[name='rules-hour-price']"));   // the step closed; the rules' own «Save» stands at the foot again
        Assert.Contains("350 ₴", cut.Find("button[name='rules-hour']").TextContent);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1000001")]
    [InlineData("")]
    public void AHourPrice_OutsideTheBounds_CannotBeSaved(string typed)
    {
        GivenRow(Row());
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".ven-rules"));
        cut.Find(".ven-rules").Click();
        cut.Find("button[name='rules-hour']").Click();

        cut.Find("input[name='rules-hour-price']").Input(typed);

        Assert.True(cut.Find("button.ar-key[aria-label='Save']").HasAttribute("disabled"));
    }

    [Fact]
    public void ARefusedSave_SaysSo_AndLeavesTheSheetOpen()
    {
        GivenRow(Row());
        _terms.SaveAsync(Arg.Any<TenantId>(), Arg.Any<RentalTermsForm>(), Arg.Any<CancellationToken>())
            .Returns<Task<RentalTermsDto>>(_ => throw new InvalidOperationException("rental_terms.evening_invalid"));
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".ven-rules"));
        cut.Find(".ven-rules").Click();

        cut.Find("button.ar-key[aria-label='Save']").Click();

        Assert.Contains("Could not save the rules", cut.Find(".hrs-notice").TextContent);
        Assert.NotEmpty(cut.FindAll(".hrs-sheet"));
    }

    [Fact]
    public void TheEveningSheet_EditsTheWindowAndTheWeekendSwitch_AndSaysTheTwoTariffs()
    {
        GivenRow(Row());
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".ven-rules"));
        cut.Find(".ven-rules").Click();
        cut.Find("button[name='rules-evening']").Click();

        Assert.Contains("17:00–19:00 = 300 ₴ + 400 ₴.", cut.Markup);
        Assert.Contains("400 ₴ · by day 300 ₴", cut.Find("button[name='rules-evening-price']").TextContent);
        cut.Find("button[name='rules-weekend']").Click();
        cut.Find("button.ar-key[aria-label='Save']").Click();

        Assert.True(SavedForm().WeekendAllDayEvening);
    }

    // D52-D1 (#10828, layer 3b) — a step REPLACES the sheet's content: one FlowSheet at every moment, the rules gone from the DOM while a step is open, «‹ the screen above» on top.
    [Fact]
    public void AStep_ReplacesTheRules_InTheSameSheet_AndTheBackLinkReturnsToThem()
    {
        GivenRow(Row());
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".ven-rules"));
        cut.Find(".ven-rules").Click();
        Assert.Single(cut.FindAll(".fsh-sheet"));

        cut.Find("button[name='rules-hour']").Click();

        Assert.Single(cut.FindAll(".fsh-sheet"));
        Assert.Empty(cut.FindAll("button[name='rules-hour']"));
        Assert.NotEmpty(cut.FindAll("input[name='rules-hour-price']"));
        Assert.Contains("Rental rules", cut.Find("button[name='rules-up']").TextContent);

        cut.Find("button[name='rules-up']").Click();

        Assert.Single(cut.FindAll(".fsh-sheet"));
        Assert.NotEmpty(cut.FindAll("button[name='rules-hour']"));
        Assert.Empty(cut.FindAll("input[name='rules-hour-price']"));
    }

    [Fact]
    public void TheEveningPriceStep_ReplacesTheEvening_AndGoesBackToItNotToTheRules()
    {
        GivenRow(Row());
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".ven-rules"));
        cut.Find(".ven-rules").Click();
        cut.Find("button[name='rules-evening']").Click();
        cut.Find("button[name='rules-evening-price']").Click();

        Assert.Single(cut.FindAll(".fsh-sheet"));
        Assert.Empty(cut.FindAll("button[name='rules-evening-price']"));
        Assert.NotEmpty(cut.FindAll("input[name='rules-evening-price-input']"));

        cut.Find("button[name='rules-up']").Click();

        Assert.NotEmpty(cut.FindAll("button[name='rules-evening-price']"));
        Assert.Empty(cut.FindAll("input[name='rules-evening-price-input']"));
    }

    // The close the sheet gives — Escape, a tap outside, a swipe — is one step back inside a step and the end of the sheet only from the rules.
    [Fact]
    public void Escape_InAStep_GoesBackOneStep_AndOnlyFromTheRulesClosesTheSheet()
    {
        GivenRow(Row());
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".ven-rules"));
        cut.Find(".ven-rules").Click();
        cut.Find("button[name='rules-evening']").Click();
        cut.Find("button[name='rules-evening-price']").Click();

        cut.Find(".fsh-sheet").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        Assert.NotEmpty(cut.FindAll("button[name='rules-evening-price']"));

        cut.Find(".fsh-sheet").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        Assert.NotEmpty(cut.FindAll("button[name='rules-hour']"));
        Assert.Single(cut.FindAll(".fsh-sheet"));

        cut.Find(".fsh-sheet").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        Assert.Empty(cut.FindAll(".fsh-sheet"));
    }

    // D52-D1 (owner 18.11): the keys of a panel are ALWAYS round keys at its foot — «Назад · Зберегти» on every step, «Назад · Готово» on the price inside the evening — never a flat button in the body, never an empty band.
    private static string[] FootKeys(IRenderedComponent<VenuesPage> cut) =>
        [.. cut.FindAll(".hrs-foot .ar--foot button.ar-key").Select(b => b.GetAttribute("aria-label") ?? string.Empty)];

    [Fact]
    public void EveryStep_HasRoundKeysAtTheFoot_BackAndSave_AndNoFlatButtonOrBandInTheBody()
    {
        GivenRow(Row());
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".ven-rules"));
        cut.Find(".ven-rules").Click();

        Assert.Equal(["Back", "Save"], FootKeys(cut));

        cut.Find("button[name='rules-hour']").Click();
        Assert.Equal(["Back", "Save"], FootKeys(cut));

        cut.Find("button[name='rules-up']").Click();
        cut.Find("button[name='rules-evening']").Click();
        Assert.Equal(["Back", "Save"], FootKeys(cut));

        cut.Find("button[name='rules-evening-price']").Click();
        Assert.Equal(["Back", "Done"], FootKeys(cut));

        // What the foot is made of: each key is ActionRow's round key — an `ar-key` with its `ar-circle` and its label under it — not a button of this sheet's own.
        cut.Find("button[name='rules-up']").Click();
        foreach (var key in cut.FindAll(".hrs-foot .ar--foot button.ar-key"))
        {
            Assert.NotNull(key.QuerySelector(".ar-circle"));
            Assert.NotEmpty(key.QuerySelector(".ar-label")!.TextContent);
        }

        // The negative half: the bands and flat buttons the owner rejected are not in the DOM at any step.
        Assert.Empty(cut.FindAll(".hrs-dock, .hrs-dk-btn, .fp"));
    }

    [Fact]
    public void TheKeysAreTheShellDocksToo_ForAPhone_AndTheForegroundOnesChangeWithTheStep()
    {
        GivenRow(Row());
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".ven-rules"));
        cut.Find(".ven-rules").Click();
        var dock = Services.GetRequiredService<ShellDockState>();

        Assert.Equal(["Back", "Save"], dock.Current!.Keys!.Select(k => k.Label));
        Assert.True(dock.Current.HiddenOnDesktop);

        cut.Find("button[name='rules-evening']").Click();
        cut.Find("button[name='rules-evening-price']").Click();

        Assert.Equal(["Back", "Done"], dock.Current!.Keys!.Select(k => k.Label));
    }

    [Fact]
    public void ThePriceField_HasTheCurrencySuffix_AndTheBackKeyLeavesTheStepWithoutSaving()
    {
        GivenRow(Row());
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".ven-rules"));
        cut.Find(".ven-rules").Click();
        cut.Find("button[name='rules-hour']").Click();

        Assert.Equal("₴", cut.Find(".lf-trailing .hrs-cur").TextContent.Trim());

        cut.Find("input[name='rules-hour-price']").Input("999");
        cut.Find("button.ar-key[aria-label='Back']").Click();

        Assert.NotEmpty(cut.FindAll("button[name='rules-hour']"));
        _terms.DidNotReceive().SaveAsync(Arg.Any<TenantId>(), Arg.Any<RentalTermsForm>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(18, 0, 22 * 60, "18–22")]
    [InlineData(18, 30, 22 * 60, "18:30–22")]
    [InlineData(18, 0, 22 * 60 + 30, "18–22:30")]
    public void TheEveningWindow_IsWrittenTheWayTheBoardWritesIt(int hour, int minute, int toMinutes, string expected) =>
        Assert.Equal(expected, HallRulesFormat.Window(new TimeOnly(hour, minute), toMinutes));

    [Fact]
    public void AnEveningThatEndsAtMidnight_IsAZeroClockInTheField_AndTwentyFourHoursInTheRow()
    {
        Assert.Equal("00:00", HallRulesFormat.Clock(24 * 60));
        Assert.Equal(24 * 60, HallRulesFormat.ParseTo("00:00", 22 * 60));
        Assert.Equal(21 * 60 + 30, HallRulesFormat.ParseTo("21:30", 22 * 60));
        Assert.Equal(22 * 60, HallRulesFormat.ParseTo("not a time", 22 * 60));
    }

    [Fact]
    public void AnEveningStartingAtMidnight_HasNoExampleHour() =>
        Assert.Null(HallRulesFormat.Example(new TimeOnly(0, 0), 30_000, 40_000));
}
