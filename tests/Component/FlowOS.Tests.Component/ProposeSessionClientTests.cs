// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Hiding;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X29 (#11658, board ProposePick) — who «Запропонувати» offers: the teachers the student follows («Мої викладачі»), and the followed spaces with the teachers
// a request can reach there («Через простір»). The real client runs over the real handlers; only the stores are doubles.
public sealed class ProposeSessionClientTests
{
    private static readonly PlatformActorId Student = PlatformActorId.New();

    private readonly IEdgeRepository _edges = Substitute.For<IEdgeRepository>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IStudioInstructorRepository _instructors = Substitute.For<IStudioInstructorRepository>();
    private readonly IPractitionerClient _practitioners = Substitute.For<IPractitionerClient>();
    private readonly ISchedulingHiddenActors _hidden = Substitute.For<ISchedulingHiddenActors>();
    private readonly IDiscoverClient _discover = Substitute.For<IDiscoverClient>();
    private readonly List<TenantId> _followedStudios = [];
    private readonly List<PlatformActorId> _followedActors = [];
    private readonly Dictionary<TenantId, List<StudioInstructor>> _rosters = [];
    private readonly Dictionary<Guid, PractitionerProfileDto> _profiles = [];
    private HiddenActorSet _hiddenSet = new(true, []);
    private readonly ICityReference _cities = Substitute.For<ICityReference>();

    private ProposeSessionClient Sut()
    {
        _edges.GetFollowedStudiosAsync(Student, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<TenantId>>(_followedStudios));
        _edges.GetFollowedActorsAsync(Student, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<PlatformActorId>>(_followedActors));
        _instructors.GetByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<StudioInstructor>>(_rosters.GetValueOrDefault(call.ArgAt<TenantId>(0)) ?? []));
        _practitioners.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(_profiles.GetValueOrDefault(call.ArgAt<PlatformActorId>(0).Value)));
        _hidden.GetAsync(HidingLevels.Everywhere, Arg.Any<CancellationToken>()).Returns(_ => _hiddenSet);

        var services = new ServiceCollection();
        services.AddSingleton(_edges).AddSingleton(_tenants).AddSingleton(_instructors).AddSingleton(_practitioners).AddSingleton(_hidden).AddSingleton(_discover);
        services.AddScoped<GetStudioInstructorsHandler>();
        services.AddScoped<GetFollowedActorsHandler>();
        return new ProposeSessionClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), _cities);
    }

    [Fact]
    public void Places_AreTheWholeCityThenItsDistricts()
    {
        _cities.All.Returns([new City("kyiv", "Київ", "у Києві", []) { Districts = [new District("podil", "Поділ", "на Подолі")] }]);

        var places = Sut().GetPlaces();

        Assert.Equal(["Київ", "Київ · Поділ"], places.Select(p => p.Label));
        Assert.Equal(["kyiv", "kyiv/podil"], places.Select(p => p.Key));
    }

    [Fact]
    public void Places_ListTheDistrictsByTheUkrainianAlphabet()
    {
        _cities.All.Returns([new City("kyiv", "Київ", "у Києві", [])
        {
            Districts = [new District("nyvky", "Нивки", "на Нивках"), new District("ipodrom", "Іподром", "на Іподромі"), new District("holosiiv", "Голосіїв", "на Голосієві")],
        }]);

        Assert.Equal(["kyiv", "kyiv/holosiiv", "kyiv/ipodrom", "kyiv/nyvky"], Sut().GetPlaces().Select(p => p.Key));
    }

    private TenantId Space(string name, bool active = true)
    {
        var id = TenantId.New();
        var tenant = Tenant.Create(id, name, "s-" + Guid.NewGuid().ToString("N")[..8]);
        tenant.SetLogo("logo.abc");
        if (!active)
            tenant.Suspend("operator", "Suspended for the test of a space that is not active.", DateTimeOffset.UnixEpoch);
        _tenants.FindAsync(id, Arg.Any<CancellationToken>()).Returns(tenant);
        _followedStudios.Add(id);
        _rosters[id] = [];
        return id;
    }

    private PlatformActorId Teacher(string name, params DisciplineDto[] disciplines)
    {
        var actor = PlatformActorId.New();
        _profiles[actor.Value] = new PractitionerProfileDto(Guid.NewGuid(), actor.Value, name, "t-" + actor.Value.ToString("N")[..8], "Active", disciplines, [], null, null, DateTimeOffset.UnixEpoch);
        return actor;
    }

    private void Teaches(TenantId space, PlatformActorId? actor, string rosterName = "Roster name")
    {
        var row = StudioInstructor.Create(space, rosterName);
        if (actor is { } linked)
            row.LinkActor(linked);
        _rosters[space].Add(row);
    }

    [Fact]
    public async Task ASpace_ListsItsLinkedTeachersWithAProfile_SortedByName()
    {
        var space = Space("Простір Дихання");
        var maria = Teacher("Марія", new DisciplineDto("Hatha", "Yoga", "Earth"));
        var andriy = Teacher("Андрій");
        Teaches(space, maria);
        Teaches(space, andriy);
        Teaches(space, null);                     // a roster name with no account: no request can reach it
        Teaches(space, PlatformActorId.New());    // an account with no practitioner profile

        var choices = await Sut().GetChoicesAsync(Student, CancellationToken.None);

        var only = Assert.Single(choices.Spaces);
        Assert.Equal("Простір Дихання", only.Name);
        Assert.Equal("logo.abc", only.LogoRef);
        Assert.Equal(["Андрій", "Марія"], only.Teachers.Select(t => t.Name));
        Assert.Equal(["Hatha"], only.Teachers[1].Disciplines);
        Assert.Equal(space.Value, only.Teachers[1].SpaceId);
    }

    [Fact]
    public async Task ASpace_ThroughWhichNoRequestReachesAnyone_IsNotOffered()
    {
        var empty = Space("Порожній");
        Teaches(empty, null);
        var hiddenSpace = Space("Схований");
        var locked = Teacher("Закритий");
        Teaches(hiddenSpace, locked);
        _hiddenSet = new HiddenActorSet(true, [locked]);
        var suspended = Space("Призупинений", active: false);
        Teaches(suspended, Teacher("Ірина"));

        var choices = await Sut().GetChoicesAsync(Student, CancellationToken.None);

        Assert.Empty(choices.Spaces);
    }

    [Fact]
    public async Task TheStudent_IsNeverOfferedThemselves()
    {
        var space = Space("Простір");
        _profiles[Student.Value] = new PractitionerProfileDto(Guid.NewGuid(), Student.Value, "Я сам", "me", "Active", [], [], null, null, DateTimeOffset.UnixEpoch);
        Teaches(space, Student);
        _followedActors.Add(Student);

        var choices = await Sut().GetChoicesAsync(Student, CancellationToken.None);

        Assert.Empty(choices.Spaces);
        Assert.Empty(choices.MyTeachers);
    }

    [Fact]
    public async Task MyTeachers_CarryTheFirstFollowedSpaceThatListsThem_AndOnlyCatalogueDisciplines()
    {
        var space = Space("Простір Дихання");
        var maria = Teacher("Марія", new DisciplineDto("Hatha", "Yoga", "Earth"), new DisciplineDto("Мій флоу", "Yoga", "Earth", IsOwn: true));
        Teaches(space, maria);
        var oleh = Teacher("Олег");
        _followedActors.AddRange([oleh, maria, PlatformActorId.New()]);   // the last has no profile: not a teacher one can ask

        var choices = await Sut().GetChoicesAsync(Student, CancellationToken.None);

        Assert.Equal(["Марія", "Олег"], choices.MyTeachers.Select(t => t.Name));
        Assert.Equal(["Hatha"], choices.MyTeachers[0].Disciplines);
        Assert.Equal("Простір Дихання", choices.MyTeachers[0].SpaceName);
        Assert.Null(choices.MyTeachers[1].SpaceId);
    }

    [Fact]
    public async Task AFollowedTeacherHiddenEverywhere_IsNotAmongMyTeachers()
    {
        var locked = Teacher("Закритий");
        var oleh = Teacher("Олег");
        _followedActors.AddRange([locked, oleh]);
        _hiddenSet = new HiddenActorSet(true, [locked]);

        var choices = await Sut().GetChoicesAsync(Student, CancellationToken.None);

        Assert.Equal(["Олег"], choices.MyTeachers.Select(t => t.Name));
    }

    [Fact]
    public async Task Search_ReturnsCatalogueMatches_WithoutTheStudent_AndAnEmptyTextAsksNothing()
    {
        var other = Guid.NewGuid();
        _discover.SearchPractitionersAsync(null, null, null, "Ма", ProposeSessionClient.SearchLimit, Arg.Any<CancellationToken>()).Returns(
        [
            new PractitionerSearchResultReadModel(Guid.NewGuid(), "Марія", "maria", [new DisciplineSearchItemDto("Hatha", "Earth")], other),
            new PractitionerSearchResultReadModel(Guid.NewGuid(), "Я сам", "me", [], Student.Value),
        ]);
        var sut = Sut();

        var found = await sut.SearchAsync(Student, "  Ма ", CancellationToken.None);
        var none = await sut.SearchAsync(Student, "   ", CancellationToken.None);

        var maria = Assert.Single(found);
        Assert.Equal(new PlatformActorId(other), maria.ActorId);
        Assert.Equal(["Hatha"], maria.Disciplines);
        Assert.Empty(none);
        await _discover.ReceivedWithAnyArgs(1).SearchPractitionersAsync(default, default, default, default, default, default);
    }
}
