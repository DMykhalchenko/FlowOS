using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Feed;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #2322 — «Простори»: unclaimed open slots aggregated across every active studio collaboration.
public sealed class SpacesFeedSourceTests
{
    private static readonly PlatformActorId ActorId = new(Guid.NewGuid());
    private static readonly DateTimeOffset From = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset To = From.AddDays(30);

    [Fact]
    public async Task GetAsync_AggregatesUnclaimedSlots_AcrossAllActiveCollaborations()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var collaborations = new FakeCollaborationClient(
        [
            Collaboration(tenantA, "Studio A", "Active"),
            Collaboration(tenantB, "Studio B", "Active"),
        ]);
        var schedule = new FakeScheduleClient(new Dictionary<Guid, IReadOnlyList<ScheduleSlotDto>>
        {
            [tenantA] = [Slot("Morning Vinyasa")],
            [tenantB] = [Slot("Evening Flow"), Slot("Aerial Basics")],
        });

        var source = new SpacesFeedSource(collaborations, schedule, NullLogger<SpacesFeedSource>.Instance);
        var items = await source.GetAsync(ActorId, From, To);

        Assert.Equal(3, items.Count);
        Assert.Contains(items, i => i.Title == "Morning Vinyasa" && i.StudioName == "Studio A");
        Assert.Contains(items, i => i.Title == "Evening Flow" && i.StudioName == "Studio B");
    }

    [Fact]
    public async Task GetAsync_SkipsNonActiveCollaborations()
    {
        var activeTenant = Guid.NewGuid();
        var pendingTenant = Guid.NewGuid();
        var collaborations = new FakeCollaborationClient(
        [
            Collaboration(activeTenant, "Active Studio", "Active"),
            Collaboration(pendingTenant, "Pending Studio", "Pending"),
        ]);
        var schedule = new FakeScheduleClient(new Dictionary<Guid, IReadOnlyList<ScheduleSlotDto>>
        {
            [activeTenant] = [Slot("Open Slot")],
            [pendingTenant] = [Slot("Should Not Appear")],
        });

        var source = new SpacesFeedSource(collaborations, schedule, NullLogger<SpacesFeedSource>.Instance);
        var items = await source.GetAsync(ActorId, From, To);

        Assert.Single(items);
        Assert.Equal("Open Slot", items[0].Title);
    }

    [Fact]
    public async Task GetAsync_OneTenantFailing_DoesNotBlankTheOthers()
    {
        var goodTenant = Guid.NewGuid();
        var badTenant = Guid.NewGuid();
        var collaborations = new FakeCollaborationClient(
        [
            Collaboration(goodTenant, "Good Studio", "Active"),
            Collaboration(badTenant, "Bad Studio", "Active"),
        ]);
        var schedule = new FakeScheduleClient(
            new Dictionary<Guid, IReadOnlyList<ScheduleSlotDto>> { [goodTenant] = [Slot("Still Here")] },
            throwingTenant: badTenant);

        var source = new SpacesFeedSource(collaborations, schedule, NullLogger<SpacesFeedSource>.Instance);
        var items = await source.GetAsync(ActorId, From, To);

        Assert.Single(items);
        Assert.Equal("Still Here", items[0].Title);
    }

    [Fact]
    public async Task GetAsync_NoActiveCollaborations_ReturnsEmpty_WithoutQueryingSchedule()
    {
        var collaborations = new FakeCollaborationClient([]);
        var schedule = new FakeScheduleClient(new Dictionary<Guid, IReadOnlyList<ScheduleSlotDto>>());

        var source = new SpacesFeedSource(collaborations, schedule, NullLogger<SpacesFeedSource>.Instance);
        var items = await source.GetAsync(ActorId, From, To);

        Assert.Empty(items);
        Assert.False(schedule.WasCalled);
    }

    private static ScheduleSlotDto Slot(string title) =>
        new(Guid.NewGuid(), title, DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1), 10, "BookingOpen");

    private static CollaborationDto Collaboration(Guid tenantId, string name, string status) =>
        new(Guid.NewGuid(), tenantId, Guid.NewGuid(), Guid.NewGuid(), status, PorukaGranted: false, TenantName: name);

    private sealed class FakeCollaborationClient(IReadOnlyList<CollaborationDto> collaborations) : ICollaborationClient
    {
        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(collaborations);

        public Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([.. collaborations.Where(c => c.Status == "Active")]);

        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<CollaborationDto> InviteAsync(
            TenantId tenantId, PlatformActorId actorId, FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty invitedBy, CancellationToken cancellationToken,
            Guid? targetStudioInstructorId = null)
            => throw new NotSupportedException();
        public Task<CollaborationDto> AcceptAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty acceptedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> DeclineAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty declinedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> WithdrawAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty withdrawnBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> PauseAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty pausedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> ResumeAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty resumedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<CollaborationDto> EndAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, string reasonCode, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty endedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> GrantPorukaAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, bool isEmergingTalent, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty grantedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeScheduleClient(
        IReadOnlyDictionary<Guid, IReadOnlyList<ScheduleSlotDto>> slotsByTenant, Guid? throwingTenant = null) : IPractitionerScheduleClient
    {
        public bool WasCalled { get; private set; }

        public Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
            PlatformActorId actorId, IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<ScheduleSlotDto>> GetUnclaimedOpenSlotsAsync(
            TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        {
            WasCalled = true;
            if (throwingTenant is { } bad && tenantId.Value == bad)
                throw new InvalidOperationException("schedule.transient_failure");
            return Task.FromResult(slotsByTenant.GetValueOrDefault(tenantId.Value, []));
        }

        public Task<ScheduleSlotDto> ClaimSlotAsync(
            TenantId tenantId, Guid slotId, PlatformActorId practitionerActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
