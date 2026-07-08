using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// TRC-FEED-PROJECTION-001 / #1904 — practitioner claims an open slot from the Spaces page.
public sealed class SpacesPageTests : FlowOSTestContext
{
    private static readonly Guid TenantIdValue = Guid.NewGuid();
    private static readonly Guid CollaborationId = Guid.NewGuid();
    private static readonly Guid ProfileId = Guid.NewGuid();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(
        FakeCollaborationClient collaborationClient, FakePractitionerScheduleClient scheduleClient)
    {
        Services.AddScoped<ICollaborationClient>(_ => collaborationClient);
        Services.AddScoped<IPractitionerScheduleClient>(_ => scheduleClient);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<SpacesPage>());
    }

    [Fact]
    public void ClickingTakeSlot_RevealsPanel_AndLoadsUnclaimedSlots()
    {
        var collaborationClient = new FakeCollaborationClient();
        var scheduleClient = new FakePractitionerScheduleClient(
            unclaimedSlots: [MakeSlot("Morning Vinyasa")]);

        var cut = RenderPage(collaborationClient, scheduleClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sp-tile")));
        cut.Find(".sp-action-btn--secondary").Click();

        cut.WaitForAssertion(() => Assert.Contains("Morning Vinyasa", cut.Markup));
    }

    [Fact]
    public void ClickingClaim_OnSuccess_RemovesRowAndShowsSuccessMessage()
    {
        var collaborationClient = new FakeCollaborationClient();
        var slot = MakeSlot("Morning Vinyasa");
        var scheduleClient = new FakePractitionerScheduleClient(unclaimedSlots: [slot]);

        var cut = RenderPage(collaborationClient, scheduleClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sp-tile")));
        cut.Find(".sp-action-btn--secondary").Click();
        cut.WaitForAssertion(() => Assert.Contains("Morning Vinyasa", cut.Markup));

        cut.Find(".sp-slot-claim").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.True(scheduleClient.ClaimCalled);
            Assert.Empty(cut.FindAll(".sp-slot-claim")); // the claimed row is gone
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    [Fact]
    public void ClickingClaim_WhenClientThrows_ShowsLocalizedInlineError_NotCrash()
    {
        var collaborationClient = new FakeCollaborationClient();
        var slot = MakeSlot("Morning Vinyasa");
        var scheduleClient = new FakePractitionerScheduleClient(
            unclaimedSlots: [slot],
            claimException: new InvalidOperationException("schedule.slot_already_claimed"));

        var cut = RenderPage(collaborationClient, scheduleClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sp-tile")));
        cut.Find(".sp-action-btn--secondary").Click();
        cut.WaitForAssertion(() => Assert.Contains("Morning Vinyasa", cut.Markup));

        cut.Find(".sp-slot-claim").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        // Row stays — claim failed, not removed.
        Assert.Contains("Morning Vinyasa", cut.Markup);
    }

    private static ScheduleSlotDto MakeSlot(string title) =>
        new(Guid.NewGuid(), title, DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1), 10, "BookingOpen");

    private sealed class FakeCollaborationClient : ICollaborationClient
    {
        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>(
                [new CollaborationDto(CollaborationId, TenantIdValue, actorId.Value, ProfileId, "Active", PorukaGranted: false)]);

        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(false);   // an Active collaboration is seeded above

        public Task<CollaborationDto> InviteAsync(TenantId tenantId, PlatformActorId actorId, FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> AcceptAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> DeclineAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> WithdrawAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> PauseAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> ResumeAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> EndAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> GrantPorukaAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, bool isEmergingTalent, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakePractitionerScheduleClient(
        IReadOnlyList<ScheduleSlotDto> unclaimedSlots, Exception? claimException = null) : IPractitionerScheduleClient
    {
        public bool ClaimCalled { get; private set; }

        public Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
            IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PractitionerCalendarDayDto>>([]);

        public Task<IReadOnlyList<ScheduleSlotDto>> GetUnclaimedOpenSlotsAsync(
            TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult(unclaimedSlots);

        public Task<ScheduleSlotDto> ClaimSlotAsync(
            TenantId tenantId, Guid slotId, PlatformActorId practitionerActorId, CancellationToken cancellationToken)
        {
            ClaimCalled = true;
            if (claimException is not null) throw claimException;
            var slot = unclaimedSlots.First(s => s.Id == slotId);
            return Task.FromResult(slot with { Status = "BookingOpen" });
        }
    }
}
