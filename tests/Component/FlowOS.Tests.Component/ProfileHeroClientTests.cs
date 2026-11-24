// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// Layer 3/4 of #11308 (the hotspot «ProfileHeroClient.GetPractitionerHeroAsync», 0 % of it ran): a host is not a practitioner and is not made one to
// have a profile (owner ruling 2026-08-30) — the hero of a person with no practitioner profile is built from the person and the studio, a teacher with
// no profile has none, and the studio's halls are the host's own only.
public sealed class ProfileHeroClientTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private readonly IPractitionerClient _practitioners = Substitute.For<IPractitionerClient>();
    private readonly IStudentClient _students = Substitute.For<IStudentClient>();
    private readonly IPersonAvatarClient _faces = Substitute.For<IPersonAvatarClient>();
    private readonly IActOccurrenceRepository _occurrences = Substitute.For<IActOccurrenceRepository>();
    private readonly IHallRepository _halls = Substitute.For<IHallRepository>();
    private readonly IDisciplineMasteryRepository _mastery = Substitute.For<IDisciplineMasteryRepository>();
    private readonly IDisciplineTaxonomyReader _taxonomy = Substitute.For<IDisciplineTaxonomyReader>();

    public ProfileHeroClientTests()
    {
        _taxonomy.GetAll().Returns([]);
        _faces.GetAsync(_actor, Arg.Any<CancellationToken>()).Returns((string?)null);
        _occurrences.CountConductedBySubjectAsync(Arg.Any<FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef>(), Arg.Any<CancellationToken>()).Returns(0);
        _occurrences.ListConductedBySubjectAsync(Arg.Any<FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<SealedOccurrenceRef>>([]));
        _mastery.FindByActorsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<FlowOS.Modules.Practitioner.Domain.Mastery.DisciplineMastery>>([]));
        _halls.GetByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Hall>>([]));
    }

    private ProfileHeroClient Client()
    {
        var provider = new ServiceCollection()
            .AddSingleton(_practitioners).AddSingleton(_students).AddSingleton(_faces).AddSingleton(_taxonomy)
            .AddSingleton(Substitute.For<ITenantRepository>())
            .AddSingleton(new GetEventDetailHandler(Substitute.For<IScheduleSlotRepository>(), Substitute.For<IStudioInstructorRepository>(), Substitute.For<IHallRepository>()))
            .AddSingleton(new GetConductedClassCountQueryHandler(_occurrences))
            .AddSingleton(new GetConductedOccurrencesBySubjectQueryHandler(_occurrences))
            .AddSingleton(new GetHallsHandler(_halls))
            .AddSingleton(new GetDisciplineMasteryHandler(_mastery))
            .BuildServiceProvider();
        return new ProfileHeroClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private PractitionerProfileDto Profile(string status = "Active", string name = "Марія Бондар", params DisciplineDto[] disciplines) =>
        new(Guid.NewGuid(), _actor.Value, name, "mariia", status, disciplines, ["g1", "g2"], "Київ", "Про себе", Anchor);

    private void StudentSays(string name) =>
        _students.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>())
            .Returns(new StudentProfileDto(Guid.NewGuid(), _actor.Value, name, "Active", [], false, null, Anchor));

    [Fact]
    public async Task ATeacherWithNoProfile_HasNoHero_AndNobodyIsAskedForAName()
    {
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>()).Returns((PractitionerProfileDto?)null);

        var hero = await Client().GetPractitionerHeroAsync(_actor, isHost: false, hostTenantId: null, isTeacher: true, CancellationToken.None);

        Assert.Null(hero);
        await _students.DidNotReceiveWithAnyArgs().GetOwnProfileAsync(default, default);
    }

    // The 403 of #4735: a host's own «Профіль» used to render the empty state whose only action was a page that refused them.
    [Fact]
    public async Task AHostWithNoPractitionerProfile_GetsAHeroFromThePerson_WithNoGalleryAndNoPublicPage()
    {
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>()).Returns((PractitionerProfileDto?)null);
        StudentSays("Олена Коваль");
        _faces.GetAsync(_actor, Arg.Any<CancellationToken>()).Returns("p.face");

        var hero = await Client().GetPractitionerHeroAsync(_actor, isHost: true, hostTenantId: null, isTeacher: false, CancellationToken.None);

        Assert.NotNull(hero);
        Assert.Equal("Олена Коваль", hero.DisplayName);
        Assert.Equal("p.face", hero.AvatarRef);
        Assert.False(hero.HasPractitionerProfile);
        Assert.False(hero.ShowGallery);
        Assert.False(hero.IsPublic);
        Assert.True(hero.IsHost);
        Assert.Null(hero.Slug);
        Assert.Null(hero.ProfileStatus);
        Assert.Null(hero.PracticeYears);
        Assert.Empty(hero.GalleryRefs);
        Assert.Equal("Wood", hero.PrimaryElement);
    }

    [Fact]
    public async Task APersonWithNoNameAnywhere_GetsAnEmptyName()
    {
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>()).Returns((PractitionerProfileDto?)null);
        _students.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>()).Returns((StudentProfileDto?)null);

        var hero = await Client().GetPractitionerHeroAsync(_actor, isHost: true, hostTenantId: null, isTeacher: false, CancellationToken.None);

        Assert.Equal(string.Empty, hero!.DisplayName);
    }

    [Fact]
    public async Task APractitionerProfile_NamesTheHero_AndItsOwnFieldsAreCarried()
    {
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>()).Returns(Profile());
        StudentSays("Не те ім’я");

        var hero = await Client().GetPractitionerHeroAsync(_actor, isHost: false, hostTenantId: null, isTeacher: true, CancellationToken.None);

        Assert.NotNull(hero);
        Assert.Equal("Марія Бондар", hero.DisplayName);
        Assert.Equal("Київ", hero.Location);
        Assert.Equal("Про себе", hero.Bio);
        Assert.Equal("mariia", hero.Slug);
        Assert.Equal(["g1", "g2"], hero.GalleryRefs);
        Assert.True(hero.ShowGallery);
        Assert.True(hero.HasPractitionerProfile);
        Assert.Equal("Active", hero.ProfileStatus);
        Assert.False(hero.IsHost);
        await _students.DidNotReceiveWithAnyArgs().GetOwnProfileAsync(default, default);
    }

    [Theory]
    [InlineData("Active", true)]
    [InlineData("Draft", false)]
    [InlineData("Suspended", false)]
    public async Task OnlyAnActiveProfile_HasAPublicPage(string status, bool isPublic)
    {
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>()).Returns(Profile(status));

        var hero = await Client().GetPractitionerHeroAsync(_actor, isHost: false, hostTenantId: null, isTeacher: true, CancellationToken.None);

        Assert.Equal(isPublic, hero!.IsPublic);
        Assert.Equal(status, hero.ProfileStatus);
    }

    [Fact]
    public async Task TheClassCount_IsTheNumberTheAttendanceTallyGaveForThisPerson()
    {
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>()).Returns(Profile());
        _occurrences.CountConductedBySubjectAsync(Arg.Any<FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef>(), Arg.Any<CancellationToken>()).Returns(37);

        var hero = await Client().GetPractitionerHeroAsync(_actor, isHost: false, hostTenantId: null, isTeacher: true, CancellationToken.None);

        Assert.Equal(37, hero!.ClassCount);
        Assert.Empty(hero.TaughtEvents);
        Assert.Empty(hero.AttendedEvents);
    }

    // The hero is a summary, not the history: only the eight latest taught classes are asked for.
    [Fact]
    public async Task TheTaughtList_AsksForTheEightLatest()
    {
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>()).Returns(Profile());

        await Client().GetPractitionerHeroAsync(_actor, isHost: false, hostTenantId: null, isTeacher: true, CancellationToken.None);

        await _occurrences.Received(1).ListConductedBySubjectAsync(
            Arg.Any<FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef>(), 8, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AHost_WithItsStudio_GetsThatStudiosHalls()
    {
        var studio = TenantId.New();
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>()).Returns(Profile());
        _halls.GetByTenantAsync(studio, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Hall>>([Hall.Create(studio, "Мала зала", 12), Hall.Create(studio, "Велика зала", 30)]));

        var hero = await Client().GetPractitionerHeroAsync(_actor, isHost: true, hostTenantId: studio.Value, isTeacher: true, CancellationToken.None);

        Assert.Equal(["Мала зала", "Велика зала"], hero!.Halls.Select(h => h.Name));
        Assert.Equal([12, 30], hero.Halls.Select(h => h.Capacity));
    }

    [Fact]
    public async Task AHostWithNoStudioOnTheContext_GetsNoHalls_AndNobodyIsAskedForThem()
    {
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>()).Returns(Profile());

        var hero = await Client().GetPractitionerHeroAsync(_actor, isHost: true, hostTenantId: null, isTeacher: true, CancellationToken.None);

        Assert.Empty(hero!.Halls);
        await _halls.DidNotReceiveWithAnyArgs().GetByTenantAsync(default, default);
    }

    [Fact]
    public async Task ANonHost_WithAStudioOnTheContext_GetsNoHalls_AndNobodyIsAskedForThem()
    {
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>()).Returns(Profile());

        var hero = await Client().GetPractitionerHeroAsync(_actor, isHost: false, hostTenantId: Guid.NewGuid(), isTeacher: true, CancellationToken.None);

        Assert.Empty(hero!.Halls);
        await _halls.DidNotReceiveWithAnyArgs().GetByTenantAsync(default, default);
    }

    [Fact]
    public async Task ADeclaredDiscipline_NamesTheHero_AndItsElementIsThePrimaryOne()
    {
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>())
            .Returns(Profile("Active", "Марія Бондар", new DisciplineDto("Йога", "Body", "Fire", IsMain: true)));

        var hero = await Client().GetPractitionerHeroAsync(_actor, isHost: false, hostTenantId: null, isTeacher: true, CancellationToken.None);

        Assert.Equal(["Йога"], hero!.DisciplineNames);
        Assert.Equal("fire", hero.PrimaryElement);
        Assert.Equal(["fire"], hero.AuraWeights.Keys);
    }
}
