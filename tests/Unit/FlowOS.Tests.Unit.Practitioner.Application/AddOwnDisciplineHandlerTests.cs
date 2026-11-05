// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #9311 — the teacher's own discipline (D49-D7) and its take-down (D49-D7a).
public sealed class AddOwnDisciplineHandlerTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly PlatformActorId Operator = PlatformActorId.New();

    private sealed class FakeCatalogue : ICatalogueReader
    {
        public IReadOnlyList<CatalogueEntry> GetAll(CatalogueKind kind) => kind == CatalogueKind.Discipline
            ? [new("Vinyasa", kind, "Віньяса", "Vinyasa", "movement-body", ["Power yoga"], "Wood")]
            : [];

        public IReadOnlyList<CatalogueGroup> GetGroups(CatalogueKind kind) => kind == CatalogueKind.Discipline
            ? [new("movement-body", kind, "Рух і тіло", "Movement & Body"), new("music", kind, "Музика", "Music")]
            : [];

        public bool TryGet(CatalogueKind kind, string key, out CatalogueEntry entry) { entry = null!; return false; }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static async Task<FakePractitionerProfileRepository> RepoAsync()
    {
        var repo = new FakePractitionerProfileRepository();
        await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena Kovalenko"), CancellationToken.None);
        return repo;
    }

    private static Task<FlowOS.Modules.Practitioner.Application.Queries.PractitionerProfileDto> AddAsync(FakePractitionerProfileRepository repo, string name, string direction = "music") =>
        new AddOwnDisciplineHandler(repo, new FakeCatalogue()).HandleAsync(new AddOwnDisciplineCommand(Actor, name, direction), CancellationToken.None);

    private static async Task<string> CodeAsync(Func<Task> act) =>
        (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    [Fact]
    public async Task AnOwnDiscipline_IsAdded_WithItsDirection_AndMarkedOwn()
    {
        var repo = await RepoAsync();

        var dto = await AddAsync(repo, "  Акройога для пар ", "movement-body");

        var d = Assert.Single(dto.Disciplines);
        Assert.Equal("Акройога для пар", d.Name);
        Assert.Equal("movement-body", d.Category);
        Assert.True(d.IsOwn);
    }

    [Theory]
    [InlineData("віньяса")]
    [InlineData("VINYASA")]
    [InlineData("power yoga")]
    public async Task ANameThatRepeatsASystemDiscipline_IsRefused(string name)
    {
        var repo = await RepoAsync();

        Assert.Equal("practitioner.own_discipline_is_system", await CodeAsync(() => AddAsync(repo, name)));
    }

    [Fact]
    public async Task AnUnknownDirection_IsRefused()
    {
        var repo = await RepoAsync();

        Assert.Equal("practitioner.own_discipline_direction_unknown", await CodeAsync(() => AddAsync(repo, "Скрипка для дітей", "nope")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Дуже довга назва власної дисципліни викладача")]
    [InlineData("Йога https://x.ua")]
    [InlineData("Пишіть @olena")]
    [InlineData("Дзвоніть 0501234567")]
    public async Task ABlankLongOrContactNameIsRefused(string name)
    {
        var repo = await RepoAsync();

        Assert.Equal("practitioner.own_discipline_name_invalid", await CodeAsync(() => AddAsync(repo, name)));
    }

    [Fact]
    public async Task ASixthOwnDiscipline_IsRefused_AndTheyCountInTheCapOfTen()
    {
        var repo = await RepoAsync();
        for (var i = 1; i <= 5; i++)
            await AddAsync(repo, $"Своя {i}");

        Assert.Equal("practitioner.too_many_own_disciplines", await CodeAsync(() => AddAsync(repo, "Своя 6")));
    }

    [Fact]
    public async Task TheSystemPicker_DoesNotDropTheOwnOnes_AndAnOwnOneCanBeStarred()
    {
        var repo = await RepoAsync();
        await AddAsync(repo, "Акройога для пар");
        var profileId = (await repo.FindByActorAsync(Actor, CancellationToken.None))!.Id;
        await new SetPractitionerDisciplineDetailHandler(repo, new FixedTime(new(2026, 11, 5, 9, 0, 0, TimeSpan.Zero)))
            .HandleAsync(new SetPractitionerDisciplineDetailCommand(Actor, "Акройога для пар", true, null, null), CancellationToken.None);

        var dto = await new SetPractitionerDisciplinesHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new SetPractitionerDisciplinesCommand(profileId, [("Hatha", "Earth")]), CancellationToken.None);

        Assert.Equal(2, dto.Disciplines.Count);
        var own = dto.Disciplines.Single(d => d.IsOwn);
        Assert.True(own.IsMain);
    }

    [Fact]
    public async Task TakeDown_RemovesAnOwnDiscipline_WithTheReason_ButNotASystemOne()
    {
        var repo = await RepoAsync();
        await AddAsync(repo, "Акройога для пар");
        var profileId = (await repo.FindByActorAsync(Actor, CancellationToken.None))!.Id;
        await new SetPractitionerDisciplinesHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new SetPractitionerDisciplinesCommand(profileId, [("Hatha", "Earth")]), CancellationToken.None);
        var handler = new TakeDownOwnDisciplineHandler(repo, new FixedTime(new(2026, 11, 5, 9, 0, 0, TimeSpan.Zero)));

        Assert.Equal("practitioner.discipline_not_own", await CodeAsync(() =>
            handler.HandleAsync(new TakeDownOwnDisciplineCommand(profileId, "Hatha", "Реклама з номером", Operator), CancellationToken.None)));
        Assert.Equal("practitioner.takedown_reason_required", await CodeAsync(() =>
            handler.HandleAsync(new TakeDownOwnDisciplineCommand(profileId, "Акройога для пар", "коротко", Operator), CancellationToken.None)));

        var dto = await handler.HandleAsync(new TakeDownOwnDisciplineCommand(profileId, "Акройога для пар", "Реклама з номером телефону", Operator), CancellationToken.None);

        Assert.Equal(["Hatha"], dto.Disciplines.Select(d => d.Name));
        var taken = (await repo.FindAsync(profileId, CancellationToken.None))!.DomainEvents
            .OfType<FlowOS.Modules.Practitioner.Domain.Events.OwnDisciplineTakenDown>().Single();
        Assert.Equal("Реклама з номером телефону", taken.Reason);
        Assert.Equal(Operator, taken.OperatorId);
    }
}
