// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.People;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// Layer 3/4 of #11308 (the hotspot «PeopleClient.ResolveNamesAsync», 0 % of it ran): a row of «Люди» takes its name from its OWN source (PEOPLE-003) — a student from the
// student profile, a teacher with a channel from the practitioner profile, a follower (or a blocked person with no relation left) from whichever profile they hold — and a row that
// already has a label asks nobody.
public sealed class PeopleClientResolveNamesTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);

    private readonly IStudentClient _students = Substitute.For<IStudentClient>();
    private readonly IPractitionerClient _practitioners = Substitute.For<IPractitionerClient>();
    private readonly IPersonAvatarClient _faces = Substitute.For<IPersonAvatarClient>();
    private readonly Dictionary<Guid, string> _faceRefs = [];

    public PeopleClientResolveNamesTests()
    {
        _faces.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(_ => (IReadOnlyDictionary<Guid, string>)_faceRefs);
    }

    private static PlatformActorId NewId() => new(Guid.NewGuid());

    private static PersonRowDto Row(PlatformActorId id, PersonRelation relations, string label = "") =>
        new(id, label, null, relations, false, false, false, null, null, 0, []);

    private void StudentProfileSays(PlatformActorId id, string? name) =>
        _students.GetOwnProfileAsync(id, Arg.Any<CancellationToken>())
            .Returns(name is null ? null : new StudentProfileDto(Guid.NewGuid(), id.Value, name, "Active", [], false, null, Anchor));

    private void PractitionerProfileSays(PlatformActorId id, string? name) =>
        _practitioners.GetOwnProfileAsync(id, Arg.Any<CancellationToken>())
            .Returns(name is null ? null : new PractitionerProfileDto(Guid.NewGuid(), id.Value, name, "slug", "Active", [], [], null, null, Anchor));

    private async Task<IReadOnlyList<PersonRowDto>> ResolveAsync(params PersonRowDto[] page)
    {
        var provider = new ServiceCollection().AddSingleton(_students).AddSingleton(_practitioners).AddSingleton(_faces).BuildServiceProvider();
        return await PeopleClient.ResolveNamesAsync(provider, page, CancellationToken.None);
    }

    [Fact]
    public async Task AnEmptyPage_IsNothing_AndNobodyIsAsked()
    {
        Assert.Empty(await ResolveAsync());

        await _faces.DidNotReceiveWithAnyArgs().GetManyAsync(default!, default);
    }

    [Fact]
    public async Task AStudent_IsNamedFromTheStudentProfile_OverTheTeachersLabel()
    {
        var id = NewId();
        StudentProfileSays(id, "Олена Коваль");

        var row = Assert.Single(await ResolveAsync(Row(id, PersonRelation.Client | PersonRelation.Student, "Оля з йоги")));

        Assert.Equal("Олена Коваль", row.DisplayName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AStudentWhoseProfileHasNoName_KeepsTheTeachersLabel(string? profileName)
    {
        var id = NewId();
        StudentProfileSays(id, profileName);

        var row = Assert.Single(await ResolveAsync(Row(id, PersonRelation.Client | PersonRelation.Student, "Оля з йоги")));

        Assert.Equal("Оля з йоги", row.DisplayName);
    }

    [Fact]
    public async Task AClientWithALabelAndNoStudentOrFollower_AsksNoProfileAtAll()
    {
        var id = NewId();

        var row = Assert.Single(await ResolveAsync(Row(id, PersonRelation.Client, "Оля з йоги")));

        Assert.Equal("Оля з йоги", row.DisplayName);
        await _students.DidNotReceiveWithAnyArgs().GetOwnProfileAsync(default, default);
        await _practitioners.DidNotReceiveWithAnyArgs().GetOwnProfileAsync(default, default);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task AFollowerWithNoLabel_IsNamedFromTheStudentProfile_First(string label)
    {
        var id = NewId();
        StudentProfileSays(id, "Олена Коваль");
        PractitionerProfileSays(id, "Олена Коваль (викладач)");

        var row = Assert.Single(await ResolveAsync(Row(id, PersonRelation.Follower, label)));

        Assert.Equal("Олена Коваль", row.DisplayName);
    }

    [Fact]
    public async Task AFollowerWithNoStudentName_IsNamedFromThePractitionerProfile()
    {
        var id = NewId();
        StudentProfileSays(id, null);
        PractitionerProfileSays(id, "Марія Бондар");

        var row = Assert.Single(await ResolveAsync(Row(id, PersonRelation.Follower)));

        Assert.Equal("Марія Бондар", row.DisplayName);
    }

    [Fact]
    public async Task AFollowerWhoHasNoNameAnywhere_IsAnEmptyName_ForTheBodyToFallBackOn()
    {
        var id = NewId();
        StudentProfileSays(id, null);
        PractitionerProfileSays(id, null);

        var row = Assert.Single(await ResolveAsync(Row(id, PersonRelation.Follower)));

        Assert.Equal(string.Empty, row.DisplayName);
    }

    // A blocked person who unfollowed has no relation left: the teacher still has to tell whom they are unblocking.
    [Fact]
    public async Task ABlockedPersonWithNoRelationLeft_IsNamedLikeAFollower()
    {
        var id = NewId();
        StudentProfileSays(id, "Олена Коваль");

        var row = Assert.Single(await ResolveAsync(Row(id, PersonRelation.None) with { IsBlocked = true }));

        Assert.Equal("Олена Коваль", row.DisplayName);
        Assert.True(row.IsBlocked);
    }

    [Fact]
    public async Task ATeacherWithAChannelAndNoLabel_IsNamedFromThePractitionerProfile_WithoutAskingTheStudentOne()
    {
        var id = NewId();
        PractitionerProfileSays(id, "Марія Бондар");

        var row = Assert.Single(await ResolveAsync(Row(id, PersonRelation.TeacherWithChannel)));

        Assert.Equal("Марія Бондар", row.DisplayName);
        await _students.DidNotReceiveWithAnyArgs().GetOwnProfileAsync(default, default);
    }

    // The teacher flag outranks the student one: such a row has a label of its own and is never renamed from a student profile.
    [Fact]
    public async Task ATeacherWhoIsAlsoAStudent_KeepsItsLabel_AndAsksNoStudentProfile()
    {
        var id = NewId();
        StudentProfileSays(id, "Не те ім’я");

        var row = Assert.Single(await ResolveAsync(Row(id, PersonRelation.TeacherWithChannel | PersonRelation.Student, "Марія Бондар")));

        Assert.Equal("Марія Бондар", row.DisplayName);
        await _students.DidNotReceiveWithAnyArgs().GetOwnProfileAsync(default, default);
    }

    [Fact]
    public async Task EveryRowOfThePage_GetsItsOwnFace_AsAMediaUrl_OrNone()
    {
        var withFace = NewId();
        var without = NewId();
        _faceRefs[withFace.Value] = "p.595b";

        var rows = await ResolveAsync(Row(withFace, PersonRelation.Client, "А"), Row(without, PersonRelation.Client, "Б"));

        Assert.Equal("/media/p.595b", rows[0].AvatarUrl);
        Assert.Null(rows[1].AvatarUrl);
    }

    [Fact]
    public async Task TheOtherFieldsOfARow_AreKeptAsTheyWere()
    {
        var id = NewId();
        var original = Row(id, PersonRelation.Client, "Оля") with { IsHidden = true, ActCount = 7, Since = Anchor };

        var row = Assert.Single(await ResolveAsync(original));

        Assert.True(row.IsHidden);
        Assert.Equal(7, row.ActCount);
        Assert.Equal(Anchor, row.Since);
        Assert.Equal(id, row.ActorId);
    }
}
