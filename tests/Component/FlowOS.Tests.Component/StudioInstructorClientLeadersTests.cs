// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12733 — «Ведучі» drew initials for a teacher with an account: the roster row has no AvatarUrl of its own, the face is the person's (#2681).
public sealed class StudioInstructorClientLeadersTests
{
    private static readonly TenantId Studio = TenantId.New();

    private static StudioInstructorClient ClientFor(IReadOnlyList<StudioInstructor> roster, IReadOnlyDictionary<Guid, string> faces)
    {
        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByTenantAsync(Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult(roster));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetFutureLedSummaryAsync(Studio, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<InstructorLedSummary>>([]));
        var avatars = Substitute.For<IPersonAvatarClient>();
        avatars.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(faces));

        var services = new ServiceCollection();
        services.AddSingleton(instructors);
        services.AddSingleton(slots);
        services.AddSingleton(avatars);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<GetStudioLeadersHandler>();
        return new StudioInstructorClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    private static StudioInstructor Teacher(string name, PlatformActorId actor, string? ownAvatar = null)
    {
        var instructor = StudioInstructor.Create(Studio, name, ownAvatar);
        instructor.LinkActor(actor);
        return instructor;
    }

    [Fact]
    public async Task GetLeaders_DrawsALinkedTeacherWithThePersonsOwnFace()
    {
        var actor = PlatformActorId.New();
        var client = ClientFor([Teacher("Марія Мельник", actor)], new Dictionary<Guid, string> { [actor.Value] = "face-1" });

        var leaders = await client.GetLeadersAsync(Studio, CancellationToken.None);

        Assert.Equal("/media/face-1", Assert.Single(leaders).AvatarUrl);
    }

    [Fact]
    public async Task GetLeaders_KeepsTheRowPhotoOfAnInstructorWithoutAnAccount()
    {
        var other = PlatformActorId.New();
        var client = ClientFor(
            [StudioInstructor.Create(Studio, "Інна", "/media/row-photo"), Teacher("Олена", other)],
            new Dictionary<Guid, string> { [other.Value] = "face-2" });

        var leaders = await client.GetLeadersAsync(Studio, CancellationToken.None);

        Assert.Equal("/media/row-photo", leaders.Single(l => l.DisplayName == "Інна").AvatarUrl);
        Assert.Equal("/media/face-2", leaders.Single(l => l.DisplayName == "Олена").AvatarUrl);
    }

    [Fact]
    public async Task GetLeaders_LeavesAPersonWithoutAFaceWithNone()
    {
        var actor = PlatformActorId.New();
        var client = ClientFor([Teacher("Максим", actor)], new Dictionary<Guid, string>());

        var leaders = await client.GetLeadersAsync(Studio, CancellationToken.None);

        Assert.Null(Assert.Single(leaders).AvatarUrl);
    }
}
