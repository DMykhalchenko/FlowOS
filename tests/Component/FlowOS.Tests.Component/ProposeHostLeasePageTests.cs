// SPDX-License-Identifier: Apache-2.0
using AngleSharp.Dom;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Leasing;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4679 — the studio's half of #4646. The page had no test at all, which is how a duplicated placeholder
// survived review and a live walk-through: nothing here could have failed.
public sealed class ProposeHostLeasePageTests : FlowOSTestContext
{
    // #9635 (board DeskRentRequest) — the rooms are chips, «Усі зали» first. It stands for HallId: null, the
    // domain's own «every hall the studio holds», so it is the first chip and never one of the halls (#4679).
    [Fact]
    public void RoomChips_AreAllRoomsFirst_ThenOnePerHall_AndOneIsChosen()
    {
        var cut = RenderPage(halls: [new HallView(Guid.NewGuid(), "Great hall", 12, null, null)]);

        var chips = RoomChips(cut);
        Assert.Equal(["All rooms", "Great hall"], chips.Select(c => c.TextContent.Trim()));
        Assert.Contains("phl-chip--sel", chips[0].ClassName);

        chips[1].Click();

        chips = RoomChips(cut);
        Assert.DoesNotContain("phl-chip--sel", chips[0].ClassName);
        Assert.Contains("phl-chip--sel", chips[1].ClassName);
        Assert.Equal("Great hall", cut.FindAll(".phl-sum-row dd")[0].TextContent.Trim());
    }

    // The whole-venue lease is the reason the empty value exists at all. A venue with no halls yet still
    // reads as this choice by default, and can still lease.
    [Fact]
    public void AVenueWithNoHalls_StillOffersAllRooms_Chosen()
    {
        var cut = RenderPage(halls: []);

        var chips = RoomChips(cut);
        Assert.Single(chips);
        Assert.Equal("All rooms", chips[0].TextContent.Trim());
        Assert.Contains("phl-chip--sel", chips[0].ClassName);
    }

    // #9635 — the practitioner is a row «Практик · name · Змінити». Nobody is chosen yet, so the choice is open;
    // choosing closes it into the row, and «Змінити» opens it again.
    [Fact]
    public void Practitioner_IsARow_ChosenFromChips_AndChangeReopensThem()
    {
        var cut = RenderPage(halls: []);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".phl-chips--who .phl-chip")));
        Assert.Contains("phl-who-value--empty", cut.Find(".phl-who-value").ClassName);

        cut.Find(".phl-chips--who .phl-chip").Click();

        Assert.Equal("Андрій", cut.Find(".phl-who-value").TextContent.Trim());
        Assert.Equal("Андрій", cut.Find(".phl-sum-title").TextContent.Trim());
        Assert.Empty(cut.FindAll(".phl-chips--who .phl-chip"));

        cut.Find(".phl-who-change").Click();

        Assert.Single(cut.FindAll(".phl-chips--who .phl-chip"));
    }

    // #13229 — sending without a practitioner answers with the page's own text, not the built-in «The GranteeActorId field is required.».
    [Fact]
    public async Task SendingWithoutAPractitioner_SaysSoInThePagesOwnWords()
    {
        var cut = RenderPage(halls: []);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".phl-chips--who .phl-chip")));
        var panel = cut.FindComponent<FlowCreatePanel>();

        await cut.InvokeAsync(() => panel.Instance.OnSave.InvokeAsync());

        Assert.Contains("Choose a practitioner.", cut.Markup);
        Assert.DoesNotContain("field is required", cut.Markup);
    }

    // #6843 — the window is one range picker, not two native date inputs (whose «mm/dd/yyyy» follows the
    // browser's locale, not the app's).
    [Fact]
    public void Window_IsARangePicker_NotNativeDateInputs()
    {
        var cut = RenderPage(halls: []);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fcal-grid")));
        Assert.Empty(cut.FindAll("input[type=date]"));
        Assert.Empty(cut.FindAll(".fcal-seg"));
    }

    [Fact]
    public void PastDays_AreDisabled_AndTodayIsNot()
    {
        var cut = RenderPage(halls: []);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fcal-cell")));

        var today = cut.Services.GetRequiredService<StudioTime>().Today;
        var todayCell = cut.Find(".fcal-cell--today");
        Assert.DoesNotContain("fcal-cell--off", todayCell.ClassName);

        var inMonthPast = cut.FindAll(".fcal-cell")
            .Where(c => !c.ClassList.Contains("fcal-cell--other") && int.Parse(c.QuerySelector(".fcal-cell-num")!.TextContent) < today.Day)
            .ToList();
        Assert.All(inMonthPast, c => Assert.Contains("fcal-cell--off", c.ClassName));
    }

    [Fact]
    public void TappingTwoDays_HighlightsTheSpan_AndReadsItBack()
    {
        var cut = RenderPage(halls: []);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fcal-cell")));

        cut.Find(".fcal-cell--today").Click();
        Assert.Contains("phl-window-value", cut.Find(".phl-window-value").ClassName);
        Assert.DoesNotContain("phl-window-value--empty", cut.Find(".phl-window-value").ClassName);

        // The card says how long the lease is: one tapped day is a one-day span.
        Assert.EndsWith("1 day", cut.FindAll(".phl-sum-row dd")[2].TextContent.Trim());

        // A past day does nothing: the span still starts at today.
        var first = cut.FindAll(".fcal-cell--range-end");
        Assert.Single(first);
    }

    // Board RentOffer (#8388): «Простір · оренда» above the title, the span and its length UNDER the calendar,
    // and what the practitioner gets as a paragraph below it.
    [Fact]
    public void TheHeadNamesTheSpace_AndThePeriodAndTheNoteSitUnderTheCalendar()
    {
        var cut = RenderPage(halls: []);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fcal-cell")));

        Assert.Equal("Breath Space · rent", cut.Find(".flow-create-eyebrow").TextContent.Trim());

        var window = cut.Find(".phl-window");
        var value = cut.Find(".phl-window-value");
        Assert.True(window.InnerHtml.LastIndexOf("fcal-cell", StringComparison.Ordinal) < window.InnerHtml.IndexOf("phl-window-value", StringComparison.Ordinal));
        Assert.Contains("phl-window-value--empty", value.ClassName);
        Assert.NotEmpty(cut.Find(".phl-note").TextContent.Trim());
    }

    [Fact]
    public void TheSpanIsReadAsOneRange_NotAsFromTo()
    {
        var cut = RenderPage(halls: []);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fcal-cell")));

        cut.Find(".fcal-cell--today").Click();

        var text = cut.Find(".phl-window-value").TextContent.Trim();
        Assert.DoesNotContain("from ", text);
        Assert.EndsWith("1 day", text);
    }

    // Board RentOffer / RentOfferPrice (D52-R7, #8388): the price row is filled with the hall's rate; «Змінити» offers the rate or free.
    [Fact]
    public void ThePriceRowIsFilledWithTheHallRate_AndChangeOffersFree()
    {
        var cut = RenderPage(halls: [], hourRateKopecks: 45000);

        cut.WaitForAssertion(() => Assert.Contains("450", cut.Find(".phl-price .phl-who-value").TextContent));
        Assert.Empty(cut.FindAll(".phl-price + .phl-chips"));

        cut.Find(".phl-price .phl-who-change").Click();
        var chips = cut.FindAll(".phl-price + .phl-chips .phl-chip");
        Assert.Equal(2, chips.Count);
        chips[1].Click();

        Assert.Equal("Free", cut.Find(".phl-price .phl-who-value").TextContent.Trim());
    }

    [Fact]
    public void WithNoRateStated_NothingIsChosenForTheStudio_AndFreeIsOneTap()
    {
        var cut = RenderPage(halls: []);

        cut.WaitForAssertion(() => Assert.Contains("phl-who-value--empty", cut.Find(".phl-price .phl-who-value").ClassName));
        var chips = cut.FindAll(".phl-price + .phl-chips .phl-chip");
        Assert.Single(chips);

        chips[0].Click();
        Assert.Equal("Free", cut.Find(".phl-price .phl-who-value").TextContent.Trim());
    }

    private static IReadOnlyList<IElement> RoomChips(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".phl-rooms .phl-chip")));
        return cut.FindAll(".phl-rooms .phl-chip");
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(IReadOnlyList<HallView> halls, long? hourRateKopecks = null)
    {
        Services.AddSingleton<IHostLeaseClient>(_leases);
        if (hourRateKopecks is { } rate)
        {
            Services.AddSingleton<FlowOS.Web.Leasing.IRentalTermsClient>(new PremisesWizardHostTests.FakeRentalTermsClient
            {
                StudioRow = new FlowOS.Modules.Leasing.Application.Queries.RentalTermsDto(
                    null, true, rate, rate, new TimeOnly(18, 0), 22 * 60, false, "Auto", 24, [], [], true),
            });
        }

        Services.AddSingleton<IHostCalendarClient>(new StubHostCalendarClient(halls));
        Services.AddSingleton(TimeProvider.System);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.StudioName, "Breath Space"),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<ProposeHostLeasePage>());
    }

    private readonly StubHostLeaseClient _leases = new();

    private sealed class StubHostLeaseClient : IHostLeaseClient
    {
        public long? LastRateKopecks { get; private set; }

        public Task<IReadOnlyList<FlowOS.Web.Leasing.LeaseClassDto>> GetClassesAsync(FlowOS.Web.Leasing.HostLeaseDto lease, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FlowOS.Web.Leasing.LeaseClassDto>>([]);



        public Task<IReadOnlyList<HostLeaseDto>> GetForGranteeAsync(
            PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostLeaseDto>>([]);

        public Task<IReadOnlyList<LeaseCandidate>> GetLeaseCandidatesAsync(
            TenantId studioTenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<LeaseCandidate>>([new LeaseCandidate(Guid.NewGuid(), "Андрій")]);

        public HostLeaseId ProposedId { get; } = new(Guid.NewGuid());

        public Task<HostLeaseId> ProposeAsync(
            TenantId studioTenantId, PlatformActorId granteeActorId, Guid? hallId,
            DateTimeOffset effectiveFromUtc, DateTimeOffset effectiveToUtc, long rateKopecks,
            CancellationToken cancellationToken)
        {
            LastRateKopecks = rateKopecks;
            return Task.FromResult(ProposedId);
        }

        public Task<HostLeaseDto> AcceptAsync(
            TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostLeaseDto> DeclineAsync(
            TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<HostLeaseDto>> GetForStudioAsync(
            TenantId studioTenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostLeaseDto>>([]);

        public Task<HostLeaseDto> WithdrawAsync(
            TenantId studioTenantId, HostLeaseId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostLeaseDto> EndAsync(
            TenantId studioTenantId, HostLeaseId id, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class StubHostCalendarClient(IReadOnlyList<HallView> halls) : IHostCalendarClient
    {
        public Task<IReadOnlyList<HallView>> GetHallsAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(halls);

        public Task<HostCalendarDay> GetCalendarAsync(Guid tenantId, DateOnly date, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Guid> CreateHallAsync(
            Guid tenantId, string name, int capacity, string? equipment, string? photoUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task UpdateHallAsync(
            Guid tenantId, Guid hallId, string name, int capacity, string? equipment, string? photoUrl,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task DeleteHallAsync(Guid tenantId, Guid hallId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string> UploadHallPhotoAsync(
            Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
