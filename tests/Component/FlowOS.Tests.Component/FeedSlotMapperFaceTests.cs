using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Feed;
using FlowOS.Web.Profile;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5565 — every row this mapper produces left InstructorPhotoUrl at its null default, so «Актуальне»
// drew the monogram for a teacher whose photo «Обране» rendered one feed-cell away (that lens resolves
// faces itself). FlowCard's letter is a FALLBACK (FlowCard spec §6, #4023), not the representation of
// a person who has a face.
//
// The tests come in pairs on purpose: "the photo is set" passes just as well on a mapper that sets it
// unconditionally, so each one is paired with the case that must come back empty.
public sealed class FeedSlotMapperFaceTests
{
    private static readonly Guid Teacher = Guid.NewGuid();
    private const string Face = "p.3fcb2708.ea008cd5";

    [Fact]
    public async Task AnInstructorWithAFace_ReachesTheRow()
    {
        var rows = await MapAsync([Slot(Teacher)], faces: new Dictionary<Guid, string> { [Teacher] = Face });

        Assert.Equal(Face, Assert.Single(rows).InstructorPhotoUrl);
    }

    // The ref is stored BARE — FlowCard builds /media/{ref} itself, and the field name is the contract:
    // a *Ref is a key, only a *Url carries the prefix (#3328). A prefixed value here would double it.
    [Fact]
    public async Task TheRowCarriesABareRef_NotAMediaUrl()
    {
        var rows = await MapAsync([Slot(Teacher)], faces: new Dictionary<Guid, string> { [Teacher] = Face });

        Assert.DoesNotContain("/media/", Assert.Single(rows).InstructorPhotoUrl);
    }

    // The negative control. GetManyAsync returns only the people who HAVE a face, so an instructor with
    // no photo is an absent key — which must stay absent rather than becoming someone else's face.
    [Fact]
    public async Task AnInstructorWithNoFace_LeavesTheRowWithout()
    {
        var rows = await MapAsync([Slot(Teacher)], faces: new Dictionary<Guid, string>());

        Assert.Null(Assert.Single(rows).InstructorPhotoUrl);
    }

    // A studio's roster can hold an instructor who is not a platform actor at all, and a slot can have no
    // instructor. Neither has a face to ask for.
    [Fact]
    public async Task ASlotWithNoInstructorActor_HasNoFace()
    {
        var rows = await MapAsync([Slot(instructorActorId: null)], faces: new Dictionary<Guid, string> { [Teacher] = Face });

        Assert.Null(Assert.Single(rows).InstructorPhotoUrl);
    }

    // One query for every face in the load, not one per row (#2681): a teacher's week is many slots and
    // one person.
    [Fact]
    public async Task ManySlotsOfOneInstructor_AskForTheirFaceOnce()
    {
        var avatars = Substitute.For<IPersonAvatarClient>();
        avatars
            .GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<Guid, string>)new Dictionary<Guid, string> { [Teacher] = Face });

        await FeedSlotMapper.MapAsync(
            [Slot(Teacher), Slot(Teacher), Slot(Teacher)],
            Substitute.For<ITenantRepository>(),
            Substitute.For<IHallRepository>(),
            avatars,
            CancellationToken.None);

        await avatars.Received(1).GetManyAsync(
            Arg.Is<IReadOnlyCollection<PlatformActorId>>(ids => ids.Count == 1),
            Arg.Any<CancellationToken>());
    }

    // A venue-less slot (#4952) — no tenant, no hall — so the substituted repositories are never asked
    // anything and the test stays about the face alone.
    private static FeedSlotDto Slot(Guid? instructorActorId) => new(
        Guid.NewGuid(),
        "Ранкова Хатха",
        DateTimeOffset.UtcNow.AddHours(1),
        DateTimeOffset.UtcNow.AddHours(2),
        TenantId: null,
        InstructorDisplayName: "Маргарита",
        CapacityTotal: 10,
        HallId: null,
        InstructorActorId: instructorActorId);

    private static async Task<IReadOnlyList<FlowOS.Web.Components.Shared.IEventFeedItem>> MapAsync(
        IReadOnlyList<FeedSlotDto> slots, IReadOnlyDictionary<Guid, string> faces)
    {
        var avatars = Substitute.For<IPersonAvatarClient>();
        avatars
            .GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(faces);

        return await FeedSlotMapper.MapAsync(
            slots,
            Substitute.For<ITenantRepository>(),
            Substitute.For<IHallRepository>(),
            avatars,
            CancellationToken.None);
    }
}
