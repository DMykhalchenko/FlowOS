using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2429 — SpaceDetail replaces the fd-sp-* card's inline «Зайняти» button: the claim lives on the
// contextual nav-dock (ShellDockState), mirroring EventDetail/StudentDetail's Dock.Enter/Exit pattern.
public sealed class SpaceDetailTests : FlowOSTestContext
{
    private static readonly TenantId StudioTenantId = new(Guid.NewGuid());

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderDetail(
        FakeClaimScheduleClient scheduleClient,
        FeedEventItemDto? slot = null,
        Action? onClaimed = null,
        Action? onClose = null)
    {
        Services.AddScoped<IPractitionerScheduleClient>(_ => scheduleClient);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<SpaceDetail>(child => child
                .Add(c => c.Slot, slot ?? Slot())
                .Add(c => c.OnClaimed, () => onClaimed?.Invoke())
                .Add(c => c.OnClose, () => onClose?.Invoke())));
    }

    [Fact]
    public void RendersStudioContext_AndClassTitleAsTheFocus()
    {
        var cut = RenderDetail(new FakeClaimScheduleClient());

        Assert.Equal("Studio A", cut.Find(".spd-hero-ctx").TextContent.Trim());
        Assert.Equal("Morning Vinyasa", cut.Find(".spd-hero-title").TextContent.Trim());
    }

    [Fact]
    public void Dock_OffersClaimAsPrimary_AndClose()
    {
        // IconName is asserted rather than Label — the label text is localized (resolves per-culture),
        // the icon name is not. Same convention as StudentDetailTests.
        RenderDetail(new FakeClaimScheduleClient());

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.NotNull(dock.Current);
        var keys = dock.Current!.Keys!;
        Assert.Contains(keys, k => k.IconName == "check" && k.Kind == DockKeyKind.Primary);
        Assert.Contains(keys, k => k.IconName == "back-arrow");
    }

    [Fact]
    public async Task ClaimKey_OnSuccess_CallsClaimSlotAsync_ThenRaisesOnClaimed()
    {
        var claimed = false;
        var scheduleClient = new FakeClaimScheduleClient();
        var cut = RenderDetail(scheduleClient, onClaimed: () => claimed = true);

        var dock = Services.GetRequiredService<ShellDockState>();
        var claimKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => claimKey.OnClick.InvokeAsync());

        Assert.True(scheduleClient.ClaimCalled);
        Assert.Equal(StudioTenantId, scheduleClient.LastTenantId);
        Assert.True(claimed);
    }

    [Fact]
    public async Task ClaimKey_WhenClientThrows_ShowsLocalizedError_AndDoesNotRaiseOnClaimed()
    {
        var claimed = false;
        var scheduleClient = new FakeClaimScheduleClient(
            claimException: new InvalidOperationException("schedule.slot_already_claimed"));
        var cut = RenderDetail(scheduleClient, onClaimed: () => claimed = true);

        var dock = Services.GetRequiredService<ShellDockState>();
        var claimKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => claimKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.False(claimed);
        // The claim key is back (not stuck disabled) so a transient failure can be retried.
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Enabled);
    }

    [Fact]
    public void Dispose_ExitsTheDock()
    {
        var cut = RenderDetail(new FakeClaimScheduleClient());
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.True(dock.ContextActive);

        cut.FindComponent<SpaceDetail>().Instance.Dispose();

        Assert.False(dock.ContextActive);
    }

    // #6726 — the sheet grammar: «Викладача не призначено» is the sheet's ONE badge (not the hero's sub-line), and the date
    // and time are labelled facts.
    [Fact]
    public void Unclaimed_IsTheOneWaitBadge_AndDateAndTimeAreLabelledFacts()
    {
        var cut = RenderDetail(new FakeClaimScheduleClient());

        var badge = Assert.Single(cut.FindAll(".spd-badge"));
        Assert.Contains("spd-badge--wait", badge.ClassList);
        Assert.Empty(cut.FindAll(".spd-hero-sub"));
        Assert.Equal(2, cut.FindAll(".spd-row").Count);
        Assert.Equal(2, cut.FindAll(".spd-row-tx").Count);
        Assert.Empty(cut.FindAll(".spd-row-ic"));
    }

    private static FeedEventItemDto Slot() => new(
        Guid.NewGuid(), "Morning Vinyasa", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
        "Studio A", InstructorDisplayName: string.Empty, CapacityTotal: 10, StudioTenantId: StudioTenantId);

    private sealed class FakeClaimScheduleClient(Exception? claimException = null) : IPractitionerScheduleClient
    {
        public bool ClaimCalled { get; private set; }
        public TenantId? LastTenantId { get; private set; }

        public Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
            PlatformActorId actorId, IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PractitionerCalendarDayDto>>([]);

        public Task<IReadOnlyList<ScheduleSlotDto>> GetUnclaimedOpenSlotsAsync(
            TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleSlotDto>>([]);

        public Task<ScheduleSlotDto> ClaimSlotAsync(
            TenantId tenantId, Guid slotId, PlatformActorId practitionerActorId, CancellationToken cancellationToken)
        {
            ClaimCalled = true;
            LastTenantId = tenantId;
            if (claimException is not null) throw claimException;
            return Task.FromResult(new ScheduleSlotDto(slotId, "Morning Vinyasa", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1), 10, "BookingOpen"));
        }
    }
}
