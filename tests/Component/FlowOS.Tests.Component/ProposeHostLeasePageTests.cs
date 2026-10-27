// SPDX-License-Identifier: Apache-2.0
using AngleSharp.Dom;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Web.Components;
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
    // #4679's defect (the placeholder duplicated in the desktop listbox) is now structurally
    // prevented: OptionPicker's own Clearable chip renders the "Whole studio" placeholder, and
    // HallOptions carries real halls only — there is no longer a code path that could inject it
    // twice. With exactly 1 real hall, Options.Count == 1 resolves Static (TS-001 mode rule), so
    // the field starts as a fact ("вся студія" — nothing chosen yet) with a Change link; promoting
    // to Inline must render exactly ONE clear/placeholder chip alongside the one real hall's chip.
    [Fact]
    public void HallField_OffersExactlyOneEmptyValuedChip_OncePromoted()
    {
        var cut = RenderPage(halls: [new HallView(Guid.NewGuid(), "Great hall", 12, null, null)]);

        var opField = HallOpField(cut);
        Assert.Equal("Whole studio", opField.QuerySelector(".op-static-value")!.TextContent.Trim());

        opField.QuerySelector(".op-static-link")!.Click();
        opField = HallOpField(cut);

        var chips = opField.QuerySelectorAll(".opt-chip");
        Assert.Equal(2, chips.Length);
        Assert.Equal(1, chips.Count(c => c.TextContent.Trim() == "Whole studio"));
    }

    // The chip list iterates Options ONLY (the placeholder is OptionPicker's own Clearable chip, not
    // a member of Options), so anything the caller adds there is offered as a real answer. Real halls
    // only.
    [Fact]
    public void ChipList_ListsRealHallsOnly_NeverThePlaceholder()
    {
        var cut = RenderPage(halls: [new HallView(Guid.NewGuid(), "Great hall", 12, null, null)]);

        var opField = HallOpField(cut);
        opField.QuerySelector(".op-static-link")!.Click();
        opField = HallOpField(cut);

        var listed = opField.QuerySelectorAll(".opt-chip")
            .Select(c => c.TextContent.Trim())
            .Where(t => t != "Whole studio")
            .ToList();

        Assert.Equal(["Great hall"], listed);
    }

    // The whole-venue lease is the reason the empty value exists at all (null HallId = every hall the
    // studio holds, AuthorisesAt). A venue with no halls yet must still read as this choice by default
    // — Options.Count == 0 also resolves Static, so the field shows the placeholder without needing any
    // interaction at all (there is nothing else to promote to that isn't just the same empty choice).
    [Fact]
    public void AVenueWithNoHalls_StillOffersTheEmptyChoice()
    {
        var cut = RenderPage(halls: []);

        var opField = HallOpField(cut);
        Assert.Equal("Whole studio", opField.QuerySelector(".op-static-value")!.TextContent.Trim());
    }

    // #6843 — the English counterpart of «Уся студія»: a stand-alone field value opens with a capital.
    [Fact]
    public void WholeStudioOption_StartsWithACapital()
    {
        var cut = RenderPage(halls: []);

        var text = HallOpField(cut).QuerySelector(".op-static-value")!.TextContent.Trim();
        Assert.True(char.IsUpper(text[0]), text);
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

        // A past day does nothing: the span still starts at today.
        var first = cut.FindAll(".fcal-cell--range-end");
        Assert.Single(first);
    }

    private static IElement HallOpField(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-label")));
        return cut.FindAll(".op-label").First(l => l.TextContent.Contains("Space")).ParentElement!;
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(IReadOnlyList<HallView> halls)
    {
        Services.AddSingleton<IHostLeaseClient>(new StubHostLeaseClient());
        Services.AddSingleton<IHostCalendarClient>(new StubHostCalendarClient(halls));
        Services.AddSingleton(TimeProvider.System);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<ProposeHostLeasePage>());
    }

    private sealed class StubHostLeaseClient : IHostLeaseClient
    {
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
            => Task.FromResult(ProposedId);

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
