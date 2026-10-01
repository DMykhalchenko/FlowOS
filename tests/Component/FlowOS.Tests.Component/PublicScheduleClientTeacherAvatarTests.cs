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

// #6749 — the teacher's face on /s/{Slug}/classes. The photo is FlowOSUser.AvatarRef in the Web layer, so the
// Scheduling projection cannot carry it; PublicScheduleClient stamps it on in ONE batched read per window.
// StudioClassesPageTests only ever feeds the page a ref, so this is the test that the ref is resolved from the
// right person and never per row.
public sealed class PublicScheduleClientTeacherAvatarTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());

    private static PublicClassSlot SlotBy(StudioInstructor? instructor) =>
        new(Guid.NewGuid(), "Class", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, 3, PublicClassStatus.Open, 50_000, InstructorName: instructor?.DisplayName, InstructorId: instructor?.Id.Value);

    private static StudioInstructor Linked(string name, PlatformActorId actor)
    {
        var i = StudioInstructor.Create(Tenant, name);
        i.LinkActor(actor);
        return i;
    }

    private static ServiceProvider Provider(IReadOnlyList<StudioInstructor> roster, IPersonAvatarClient avatars)
    {
        var repo = Substitute.For<IStudioInstructorRepository>();
        repo.GetByTenantAsync(Tenant, Arg.Any<CancellationToken>()).Returns(roster);
        return new ServiceCollection().AddSingleton(repo).AddSingleton(avatars).BuildServiceProvider();
    }

    [Fact]
    public async Task LinkedTeacherWithAPhoto_GetsTheirRef_AndTwoSlotsCostOneBatch()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var ada = Linked("Ada", actor);
        var avatars = Substitute.For<IPersonAvatarClient>();
        avatars.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, string> { [actor.Value] = "t.ada.1" });
        using var sp = Provider([ada], avatars);

        var result = await PublicScheduleClient.WithTeacherAvatarsAsync(sp, Tenant, [SlotBy(ada), SlotBy(ada)], CancellationToken.None);

        Assert.All(result, s => Assert.Equal("t.ada.1", s.TeacherAvatarRef));
        await avatars.Received(1).GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TeacherWithNoPhoto_ResolvesToNull_SoTheViewDrawsTheInitial()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var ada = Linked("Ada", actor);
        var avatars = Substitute.For<IPersonAvatarClient>();
        avatars.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, string>());
        using var sp = Provider([ada], avatars);

        var result = await PublicScheduleClient.WithTeacherAvatarsAsync(sp, Tenant, [SlotBy(ada)], CancellationToken.None);

        Assert.Null(Assert.Single(result).TeacherAvatarRef);
    }

    // Control for the two above: an instructor never linked to a platform actor has no photo to find, and the
    // avatar client is not even asked — an empty batch is not a "no photo" answer, it is no question.
    [Fact]
    public async Task UnlinkedTeacher_IsNeverLookedUp()
    {
        var unlinked = StudioInstructor.Create(Tenant, "Grace");
        var avatars = Substitute.For<IPersonAvatarClient>();
        using var sp = Provider([unlinked], avatars);

        var result = await PublicScheduleClient.WithTeacherAvatarsAsync(sp, Tenant, [SlotBy(unlinked)], CancellationToken.None);

        Assert.Null(Assert.Single(result).TeacherAvatarRef);
        await avatars.DidNotReceive().GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SlotWithNoInstructor_ReadsNothing()
    {
        var avatars = Substitute.For<IPersonAvatarClient>();
        using var sp = Provider([], avatars);

        var result = await PublicScheduleClient.WithTeacherAvatarsAsync(sp, Tenant, [SlotBy(null)], CancellationToken.None);

        Assert.Null(Assert.Single(result).TeacherAvatarRef);
        await avatars.DidNotReceive().GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>());
    }
}
