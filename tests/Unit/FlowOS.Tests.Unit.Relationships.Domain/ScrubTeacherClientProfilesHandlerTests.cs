using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #7481 / INV-REL-004 — a studio erased a client: every teacher's one-time copy of the first name goes, once.
public sealed class ScrubTeacherClientProfilesHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 9, 0, 0, TimeSpan.Zero);

    private static TeacherClientProfile Profile(PlatformActorId teacher, PlatformActorId client, string? label, string? note = null)
    {
        var profile = TeacherClientProfile.ProvisionOnFirstContact(teacher, client, label, Now);
        profile.SetNote(note);
        return profile;
    }

    [Fact]
    public async Task Erasure_EmptiesTheLabelOnEveryTeachersProfile_AndLeavesOtherPeopleAlone()
    {
        var client = PlatformActorId.New();
        var other = PlatformActorId.New();
        var repo = new FakeTeacherClientRepository();
        var first = Profile(PlatformActorId.New(), client, "Оля", "тримає спину");
        var second = Profile(PlatformActorId.New(), client, "Оля");
        var bystander = Profile(PlatformActorId.New(), other, "Іра");
        foreach (var p in new[] { first, second, bystander })
            await repo.AddProfileAsync(p, default);

        var scrubbed = await new ScrubTeacherClientProfilesHandler(repo).HandleAsync(new ScrubTeacherClientProfilesCommand(client), default);

        Assert.Equal(2, scrubbed);
        Assert.Null(first.DisplayLabel);
        Assert.Null(first.Note);
        Assert.Null(second.DisplayLabel);
        Assert.Equal("Іра", bystander.DisplayLabel);
    }

    [Fact]
    public async Task Redelivery_IsIdempotent_AndWritesNothing()
    {
        var client = PlatformActorId.New();
        var repo = new FakeTeacherClientRepository();
        await repo.AddProfileAsync(Profile(PlatformActorId.New(), client, "Оля"), default);
        var handler = new ScrubTeacherClientProfilesHandler(repo);

        await handler.HandleAsync(new ScrubTeacherClientProfilesCommand(client), default);
        var saves = repo.SaveChangesCallCount;
        var again = await handler.HandleAsync(new ScrubTeacherClientProfilesCommand(client), default);

        Assert.Equal(0, again);
        Assert.Equal(saves, repo.SaveChangesCallCount);
    }

    [Fact]
    public async Task AClientWithoutALinkedActor_DoesNothing()
    {
        var repo = new FakeTeacherClientRepository();
        var profile = Profile(PlatformActorId.New(), PlatformActorId.New(), "Оля");
        await repo.AddProfileAsync(profile, default);

        var scrubbed = await new ScrubTeacherClientProfilesHandler(repo).HandleAsync(new ScrubTeacherClientProfilesCommand(null), default);

        Assert.Equal(0, scrubbed);
        Assert.Equal("Оля", profile.DisplayLabel);
        Assert.Equal(0, repo.SaveChangesCallCount);
    }
}
