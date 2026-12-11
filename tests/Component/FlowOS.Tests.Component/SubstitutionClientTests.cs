// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12607 — the real client over the real handlers: the host who picks their own teacher card is ASSIGNED at once; another teacher is still asked.
public sealed class SubstitutionClientTests
{
    private static readonly DateTimeOffset Start = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _tenant = TenantId.New();
    private readonly PlatformActorId _host = PlatformActorId.New();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IStudioInstructorRepository _instructors = Substitute.For<IStudioInstructorRepository>();
    private readonly ISubstitutionRequestRepository _requests = Substitute.For<ISubstitutionRequestRepository>();
    private readonly ScheduleSlot _slot;

    public SubstitutionClientTests()
    {
        var maria = StudioInstructor.Create(_tenant, "Марія Бондар");
        _slot = ScheduleSlot.Create(_tenant, "Практика", new TimeRange(Start, Start.AddMinutes(60)), 10, "yoga", HallId.New(), maria.Id);
        _slot.OpenBooking();
        _slots.FindAsync(_slot.Id, _tenant, Arg.Any<CancellationToken>()).Returns(_slot);
    }

    private StudioInstructor Card(PlatformActorId linkedTo)
    {
        var card = StudioInstructor.Create(_tenant, "Олена Коваль");
        card.LinkActor(linkedTo);
        _instructors.FindAsync(card.Id, _tenant, Arg.Any<CancellationToken>()).Returns(card);
        return card;
    }

    private SubstitutionClient Client()
    {
        var authority = Substitute.For<ISpaceAuthority>();
        authority.IsOwnerOrAdminAsync(_host, _tenant, Arg.Any<CancellationToken>()).Returns(true);

        var services = new ServiceCollection();
        services.AddSingleton(authority);
        services.AddSingleton(_slots);
        services.AddSingleton(_instructors);
        services.AddSingleton(Substitute.For<IPractitionerAvailabilityRepository>());
        services.AddSingleton(_requests);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ReplaceLeaderHandler>();
        services.AddScoped<RequestSubstitutionHandler>();
        return new SubstitutionClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<SubstitutionClient>.Instance);
    }

    [Fact]
    public async Task TheHostsOwnCard_IsAssignedAtOnce_NobodyIsAsked()
    {
        var mine = Card(_host);

        var outcome = await Client().ReplaceAsync(_host, _tenant.Value, _slot.Id.Value, mine.Id.Value, SubstitutionScope.ThisClass, CancellationToken.None);

        Assert.Equal(SubstitutionOutcome.Assigned, outcome);
        Assert.Equal(mine.Id, _slot.InstructorId);
        await _requests.DidNotReceive().AddAsync(Arg.Any<SubstitutionRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnotherTeachersCard_IsAsked_AndTheClassKeepsItsLeader()
    {
        var leader = _slot.InstructorId;
        var hers = Card(PlatformActorId.New());

        var outcome = await Client().ReplaceAsync(_host, _tenant.Value, _slot.Id.Value, hers.Id.Value, SubstitutionScope.ThisClass, CancellationToken.None);

        Assert.Equal(SubstitutionOutcome.Asked, outcome);
        Assert.Equal(leader, _slot.InstructorId);
        await _requests.Received(1).AddAsync(Arg.Any<SubstitutionRequest>(), Arg.Any<CancellationToken>());
    }
}
