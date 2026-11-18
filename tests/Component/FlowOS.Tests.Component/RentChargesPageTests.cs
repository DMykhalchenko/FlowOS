using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Leasing;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4642 — the practitioner's cross-venue rent obligations. Read-only, matching CollaborationsPage's own
// canon (no filter/tab, no CTA on empty, unresolved landlord falls back to a generic label).
public sealed class RentChargesPageTests : FlowOSTestContext
{
    [Fact]
    public void PopulatedList_ShowsLandlordName_AmountAndStatus()
    {
        var client = new FakeRentChargeClient([Dto(landlordName: "Sakura Yoga Studio", status: "Due", amountKopecks: 60000)]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Contains("Sakura Yoga Studio", cut.Markup));
        // #4642/component-test convention — a bUnit-hosted IStringLocalizer resolves the NEUTRAL
        // (English) resx, not uk, regardless of OS locale (feedback: "component tests resolve EN
        // copy, not uk" — the right sentence in the wrong language means the TEST is wrong here).
        Assert.Contains("Due", cut.Markup);
    }

    [Fact]
    public void UnresolvableLandlord_FallsBackToGenericLabel_NotRawGuid()
    {
        var tenantId = Guid.NewGuid();
        var client = new FakeRentChargeClient([Dto(landlordTenantId: tenantId, landlordName: "", status: "Due")]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Contains("Studio", cut.Markup));
        Assert.DoesNotContain(tenantId.ToString()[..8], cut.Markup);
    }

    [Fact]
    public void EveryStatus_RendersInOneFlatList_NoFilterOrTab()
    {
        var client = new FakeRentChargeClient([
            Dto(landlordName: "A", status: "Due"),
            Dto(landlordName: "B", status: "Settled"),
            Dto(landlordName: "C", status: "Cancelled"),
        ]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".rc-row").Count));
        Assert.DoesNotContain(cut.FindAll("[role=tab]"), _ => true);
    }

    [Fact]
    public void AStatusThePageDoesNotKnow_IsNeverPrintedRaw()
    {
        var client = new FakeRentChargeClient([Dto(landlordName: "A", status: "InternalHoldState")]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".rc-row")));
        Assert.DoesNotContain("InternalHoldState", cut.Find(".rc-status").TextContent);
        Assert.Equal("Status unavailable", cut.Find(".rc-status").TextContent.Trim());
    }

    [Fact]
    public void Charges_AreGroupedByMonth_NewestFirst_WithTheSumDueOrElsePaid()
    {
        var client = new FakeRentChargeClient([
            Dto(landlordName: "A", status: "Due", amountKopecks: 60000, recordedAt: new DateTimeOffset(2026, 11, 4, 10, 0, 0, TimeSpan.Zero)),
            Dto(landlordName: "B", status: "Settled", amountKopecks: 38000, recordedAt: new DateTimeOffset(2026, 10, 21, 10, 0, 0, TimeSpan.Zero)),
            Dto(landlordName: "C", status: "Waived", amountKopecks: 45000, recordedAt: new DateTimeOffset(2026, 10, 9, 10, 0, 0, TimeSpan.Zero)),
            Dto(landlordName: "D", status: "Cancelled", amountKopecks: 38000, recordedAt: new DateTimeOffset(2026, 9, 2, 10, 0, 0, TimeSpan.Zero)),
        ]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".rc-month").Count));
        var sums = cut.FindAll(".rc-month").Select(m => m.QuerySelector(".rc-month-sum")?.TextContent).ToList();
        Assert.Contains("due", sums[0]);
        Assert.Contains("paid", sums[1]);
        Assert.DoesNotContain("450", sums[1]);
        Assert.Null(sums[2]);
    }

    [Fact]
    public void DueRow_OffersNoAction_ThePayerHasNoTransition()
    {
        var client = new FakeRentChargeClient([Dto(landlordName: "Sakura Yoga Studio", status: "Due")]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".rc-row")));
        Assert.Empty(cut.FindAll("button"));
        Assert.Empty(cut.FindAll("a"));
        Assert.Equal("SY", cut.Find(".rc-disc").TextContent);
    }

    // #10732 (audit class К5) — a failed read ends the loading state with an error and a retry, never «Loading» for ever; the retry shows the charges once the read works.
    [Fact]
    public void WhenTheReadFails_ShowsAnErrorWithARetry_ThenTheRetryShowsTheCharges()
    {
        var client = new FakeRentChargeClient([Dto(landlordName: "Sakura Yoga Studio", status: "Due")]) { FailingReads = 1 };

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert] button")));
        Assert.DoesNotContain("Sakura Yoga Studio", cut.Markup);

        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() => Assert.Contains("Sakura Yoga Studio", cut.Markup));
    }

    [Fact]
    public void NoRentCharges_ShowsEmptyState_WithNoActionOffered()
    {
        var client = new FakeRentChargeClient([]);

        var cut = RenderPage(client);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-empty-state")));
        Assert.Empty(cut.FindAll("button"));
        Assert.Empty(cut.FindAll("a"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(IRentChargeClient client)
    {
        Services.AddSingleton(client);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<RentChargesPage>());
    }

    private static RentChargeDto Dto(
        string landlordName, string status, long amountKopecks = 60000, Guid? landlordTenantId = null, DateTimeOffset? recordedAt = null) => new(
        Guid.NewGuid(), landlordTenantId ?? Guid.NewGuid(), landlordName, "Practitioner", Guid.NewGuid(),
        PayerDisplayName: string.Empty, OccurrenceRef: $"slot-{Guid.NewGuid():N}", AmountKopecks: amountKopecks,
        Status: status, RecordedAt: recordedAt ?? DateTimeOffset.UtcNow, SettledAt: null, WaivedAt: null, CancelledAt: null,
        TerminalReasonCode: null);

    private sealed class FakeRentChargeClient(IReadOnlyList<RentChargeDto> forPractitioner) : IRentChargeClient
    {
        public Task<RentLedgerDto> GetLedgerAsync(TenantId landlordTenantId, CancellationToken cancellationToken) => Task.FromResult(new RentLedgerDto([], [], 0, 0, 2026, 11));


        public Task<RentUseSummary> GetUseForLeaseAsync(
            TenantId landlordTenantId, FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId leaseId, CancellationToken ct)
            => Task.FromResult(new RentUseSummary(0, 0, 0, 0, 0));

        public Task<IReadOnlyList<RentChargeDto>> GetForLandlordAsync(
            TenantId landlordTenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        // #10732 — the first N reads fail, so the error state and its retry can be tested.
        public int FailingReads { get; set; }

        public Task<IReadOnlyList<RentChargeDto>> GetForPractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            if (FailingReads > 0)
            {
                FailingReads--;
                throw new InvalidOperationException("read failed");
            }

            return Task.FromResult(forPractitioner);
        }

        public Task<RentChargeDto> SettleAsync(TenantId landlordTenantId, RentChargeId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<RentChargeDto> WaiveAsync(TenantId landlordTenantId, RentChargeId id, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
