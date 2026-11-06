using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4642 — RentChargeDetail: «Отримано» settles on one tap (RentCharge.Settle takes no argument, DEC-096
// makes the caller's own tenant scope the enforcement); «Не стягувати» gates on a required reason, the same
// law PaymentDetail's method radiogroup follows for its own required input.
public sealed class RentChargeDetailTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    private IRenderedComponent<RentChargeDetail> RenderDetail(
        FakeRentChargeClient client, RentChargeFeedItem? item = null,
        Action? onResolved = null, Action? onClose = null)
    {
        Services.AddScoped<IRentChargeClient>(_ => client);

        return Render<RentChargeDetail>(p => p
            .Add(c => c.Charge, item ?? Item())
            .Add(c => c.LandlordTenantId, TenantGuid)
            .Add(c => c.OnResolved, () => onResolved?.Invoke())
            .Add(c => c.OnClose, () => onClose?.Invoke()));
    }

    [Fact]
    public void RendersPayerContext_AndAmountFocus()
    {
        var cut = RenderDetail(new FakeRentChargeClient());

        Assert.Equal("Марта Дорошенко", cut.Find(".rc-hero-ctx").TextContent.Trim());
        Assert.Contains("600", cut.Find(".rc-hero-title").TextContent);
    }

    [Fact]
    public void Due_OffersSettleAndWaiveKeys_BothEnabled()
    {
        var cut = RenderDetail(new FakeRentChargeClient());
        var dock = Services.GetRequiredService<ShellDockState>();

        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Kind == DockKeyKind.Primary && k.Enabled);
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "cancel" && k.Enabled);
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "back-arrow");
    }

    [Fact]
    public async Task SettleKey_OnSuccess_CallsSettleAsync_ThenRaisesOnResolved()
    {
        var resolved = false;
        var client = new FakeRentChargeClient();
        var cut = RenderDetail(client, onResolved: () => resolved = true);

        var dock = Services.GetRequiredService<ShellDockState>();
        var settleKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => settleKey.OnClick.InvokeAsync());

        Assert.True(client.SettleCalled);
        Assert.Equal(TenantGuid, client.LastLandlordTenantId?.Value);
        Assert.True(resolved);
    }

    [Fact]
    public void WaiveKey_OpensReasonField_AndStaysDisabledUntilNonBlank()
    {
        var cut = RenderDetail(new FakeRentChargeClient());
        var dock = Services.GetRequiredService<ShellDockState>();

        var waiveKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "cancel");
        cut.InvokeAsync(() => waiveKey.OnClick.InvokeAsync());

        Assert.NotEmpty(cut.FindAll("input"));
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "cancel" && k.Kind == DockKeyKind.Primary && !k.Enabled);

        cut.Find("input").Input("перший місяць у подарунок");

        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "cancel" && k.Kind == DockKeyKind.Primary && k.Enabled);
    }

    [Fact]
    public async Task WaiveKey_OnSuccess_CallsWaiveAsync_WithTheReason_ThenRaisesOnResolved()
    {
        var resolved = false;
        var client = new FakeRentChargeClient();
        var cut = RenderDetail(client, onResolved: () => resolved = true);
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.IconName == "cancel").OnClick.InvokeAsync());
        cut.Find("input").Input("перший місяць у подарунок");

        var waiveKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "cancel" && k.Kind == DockKeyKind.Primary);
        await cut.InvokeAsync(() => waiveKey.OnClick.InvokeAsync());

        Assert.True(client.WaiveCalled);
        Assert.Equal("перший місяць у подарунок", client.LastWaiveReason);
        Assert.True(resolved);
    }

    [Fact]
    public async Task SettleKey_WhenClientThrows_ShowsLocalizedError_AndDoesNotRaiseOnResolved()
    {
        var resolved = false;
        var client = new FakeRentChargeClient(settleException: new InvalidOperationException("rent_charge.already_terminal"));
        var cut = RenderDetail(client, onResolved: () => resolved = true);
        var dock = Services.GetRequiredService<ShellDockState>();

        var settleKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => settleKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.False(resolved);
    }

    [Fact]
    public void Terminal_OffersOnlyBack_AndRendersTheOutcome()
    {
        var cut = RenderDetail(new FakeRentChargeClient(), item: Item(status: "Settled"));
        var dock = Services.GetRequiredService<ShellDockState>();

        Assert.DoesNotContain(dock.Current!.Keys!, k => k.IconName is "check" or "cancel");
        Assert.Single(dock.Current!.Keys!, k => k.IconName == "back-arrow");
    }

    [Fact]
    public void Waived_ShowsATypedReason_AsWritten()
    {
        using var culture = UiCultureScope.Use("uk");

        var cut = RenderDetail(new FakeRentChargeClient(), item: Item(status: "Waived", reason: "пов’язана особа"));

        Assert.Equal("пов’язана особа", cut.Find(".rc-row-rt").TextContent.Trim());
        Assert.Equal("Причина", cut.Find(".rc-row-tx").TextContent.Trim());
    }

    [Fact]
    public void Waived_ShowsAKnownReasonCode_AsItsSentence()
    {
        using var culture = UiCultureScope.Use("uk");

        var cut = RenderDetail(new FakeRentChargeClient(), item: Item(status: "Waived", reason: "scheduling.instructor_duplicate_placeholder_name"));

        Assert.Equal("Викладач із таким іменем уже є в списку.", cut.Find(".rc-row-rt").TextContent.Trim());
    }

    // #6726 — the sheet grammar: the charge's state is ONE outlined badge; the row that remains is the reason alone.
    [Theory]
    [InlineData("Due", "wait")]
    [InlineData("Settled", "ok")]
    [InlineData("Waived", "term")]
    [InlineData("Cancelled", "term")]
    public void ShowsOneBadge_ToneFollowingTheOutcome(string status, string tone)
    {
        var cut = RenderDetail(new FakeRentChargeClient(), item: Item(status: status));

        Assert.Contains($"rc-badge--{tone}", Assert.Single(cut.FindAll(".rc-badge")).ClassList);
    }

    [Fact]
    public void AnUnknownStatus_DrawsNoBadge_NotTheEnumName()
    {
        var cut = RenderDetail(new FakeRentChargeClient(), item: Item(status: "Disputed"));

        Assert.Empty(cut.FindAll(".rc-badge"));
        Assert.DoesNotContain("Disputed", cut.Markup);
    }

    [Fact]
    public void Terminal_WithNoReason_DrawsNoFactRow()
    {
        var cut = RenderDetail(new FakeRentChargeClient(), item: Item(status: "Settled"));

        Assert.Empty(cut.FindAll(".rc-row"));
    }

    private static RentChargeFeedItem Item(string status = "Due", string? reason = null) => new(new RentChargeDto(
        Guid.NewGuid(), TenantGuid, LandlordName: string.Empty, PayerKind: "Practitioner",
        PayerId: Guid.NewGuid(), PayerDisplayName: "Марта Дорошенко", OccurrenceRef: $"slot-{Guid.NewGuid():N}",
        AmountKopecks: 60000, Status: status, RecordedAt: DateTimeOffset.UtcNow,
        SettledAt: null, WaivedAt: null, CancelledAt: null, TerminalReasonCode: reason));

    private sealed class FakeRentChargeClient(Exception? settleException = null) : IRentChargeClient
    {
        public Task<RentLedgerDto> GetLedgerAsync(TenantId landlordTenantId, CancellationToken cancellationToken) => Task.FromResult(new RentLedgerDto([], [], 0, 0, 2026, 11));


        public Task<RentUseSummary> GetUseForLeaseAsync(
            TenantId landlordTenantId, FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId leaseId, CancellationToken ct)
            => Task.FromResult(new RentUseSummary(0, 0, 0, 0, 0));

        public bool SettleCalled { get; private set; }
        public bool WaiveCalled { get; private set; }
        public TenantId? LastLandlordTenantId { get; private set; }
        public string? LastWaiveReason { get; private set; }

        public Task<IReadOnlyList<RentChargeDto>> GetForLandlordAsync(
            TenantId landlordTenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<RentChargeDto>> GetForPractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<RentChargeDto> SettleAsync(TenantId landlordTenantId, RentChargeId id, CancellationToken cancellationToken)
        {
            SettleCalled = true;
            LastLandlordTenantId = landlordTenantId;
            if (settleException is not null) throw settleException;
            return Task.FromResult(new RentChargeDto(
                id.Value, landlordTenantId.Value, string.Empty, "Practitioner", Guid.NewGuid(), string.Empty,
                "slot-x", 60000, "Settled", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null, null));
        }

        public Task<RentChargeDto> WaiveAsync(TenantId landlordTenantId, RentChargeId id, string reasonCode, CancellationToken cancellationToken)
        {
            WaiveCalled = true;
            LastLandlordTenantId = landlordTenantId;
            LastWaiveReason = reasonCode;
            return Task.FromResult(new RentChargeDto(
                id.Value, landlordTenantId.Value, string.Empty, "Practitioner", Guid.NewGuid(), string.Empty,
                "slot-x", 60000, "Waived", DateTimeOffset.UtcNow, null, DateTimeOffset.UtcNow, null, reasonCode));
        }
    }
}
