using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Feed;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5605 — an EMPTY discipline filter means UNFILTERED to GetPublicOpenSlotsQuery, so a student who chose
// no disciplines must never reach the query: the widget would list every class on the platform under a
// heading promising the student's own. The scope factory is the observable — the discovery read opens a
// scope before anything else, so "no scope opened" is "no query ran".
public sealed class WorkspaceUpcomingSourceTests
{
    [Fact]
    public async Task StudentWithNoDisciplines_NeverQueriesDiscovery()
    {
        var scopes = Substitute.For<IServiceScopeFactory>();
        var sut = Build(scopes, Profile([]));

        var items = await sut.GetAsync(new PlatformActorId(Guid.NewGuid()), null, CancellationToken.None);

        Assert.Empty(items);
        scopes.DidNotReceive().CreateScope();
    }

    [Fact]
    public async Task Control_StudentWithDisciplines_QueriesDiscovery()
    {
        var scopes = Substitute.For<IServiceScopeFactory>();
        var sut = Build(scopes, Profile(["yoga"]));

        await sut.GetAsync(new PlatformActorId(Guid.NewGuid()), null, CancellationToken.None);

        scopes.Received(1).CreateScope();
    }

    private static WorkspaceUpcomingSource Build(IServiceScopeFactory scopes, StudentProfileDto profile)
    {
        var students = Substitute.For<IStudentClient>();
        students.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(profile);
        var discovery = new DiscoveryFeedSource(Substitute.For<IPersonAvatarClient>(), scopes);
        return new WorkspaceUpcomingSource(
            students, discovery, scopes, TimeProvider.System, NullLogger<WorkspaceUpcomingSource>.Instance);
    }

    private static StudentProfileDto Profile(IReadOnlyList<string> disciplines) => new(
        Guid.NewGuid(), Guid.NewGuid(), "Студентка", "Active", disciplines, false, null, DateTimeOffset.UtcNow);
}

// #5794 — this widget rendered "N місць" (total only) for every card because DiscoveryFeedSource always
// leaves CapacityBooked null (it stays a pure slot-discovery join, ADR-0014); ApplyBookedCounts is the
// pure re-projection that batch-fills it, tested here without a DB (same pattern as
// FeedBookedCountEnrichmentTests → DefaultActiveFeedStore.ApplyBookedCounts).
public sealed class WorkspaceUpcomingSourceApplyBookedCountsTests
{
    private static readonly DateTimeOffset When = new(2026, 9, 17, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void StampsConfirmedCount_OnEachSlot()
    {
        var slotId = Guid.NewGuid();
        IReadOnlyList<DiscoverySlotFeedItemDto> slots = [Slot(slotId, capacity: 12)];

        var result = WorkspaceUpcomingSource.ApplyBookedCounts(slots, new Dictionary<Guid, int> { [slotId] = 1 });

        Assert.Equal(1, result[0].CapacityBooked);
    }

    [Fact]
    public void ASlotWithNoConfirmedBooking_ReadsAsZero_NotNull()
    {
        var slotId = Guid.NewGuid();
        IReadOnlyList<DiscoverySlotFeedItemDto> slots = [Slot(slotId, capacity: 12)];

        var result = WorkspaceUpcomingSource.ApplyBookedCounts(slots, new Dictionary<Guid, int>());

        Assert.Equal(0, result[0].CapacityBooked);
    }

    private static DiscoverySlotFeedItemDto Slot(Guid id, int capacity) => new(
        id, "Хатха-йога", When, When.AddHours(1), "Демо-стенд", "demo-stand", "Демо Викладач", capacity,
        AccentElementSlug: null, InstructorElement: null, InstructorAvatarRef: null);
}
