// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #9311 — ★ / «з 2012» / «сертифікат або освіта» of a chosen discipline, through the handler and onto the DTO.
public sealed class SetPractitionerDisciplineDetailHandlerTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly TimeProvider Time = new FixedTime(new DateTimeOffset(2026, 11, 5, 9, 0, 0, TimeSpan.Zero));

    private static async Task<(FakePractitionerProfileRepository Repo, Guid ProfileId)> RepoWithDisciplinesAsync()
    {
        var repo = new FakePractitionerProfileRepository();
        var profile = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena Kovalenko"), CancellationToken.None);
        var dto = await new SetPractitionerDisciplinesHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new SetPractitionerDisciplinesCommand(
                new(profile.Id), [("Hatha", "Earth"), ("Vinyasa", "Wood")]), CancellationToken.None);
        return (repo, dto.Id);
    }

    [Fact]
    public async Task SetsTheDetail_AndReturnsItOnTheDto()
    {
        var (repo, _) = await RepoWithDisciplinesAsync();

        var dto = await new SetPractitionerDisciplineDetailHandler(repo, Time).HandleAsync(
            new SetPractitionerDisciplineDetailCommand(Actor, "Hatha", true, 2012, "RYT 500"), CancellationToken.None);

        var hatha = dto.Disciplines.Single(d => d.Name == "Hatha");
        Assert.True(hatha.IsMain);
        Assert.Equal(2012, hatha.SinceYear);
        Assert.Equal("RYT 500", hatha.Credential);
        Assert.False(dto.Disciplines.Single(d => d.Name == "Vinyasa").IsMain);
        Assert.True(repo.SaveChangesCalled);
    }

    [Fact]
    public async Task ReplacingTheSet_WithOnlyNames_KeepsTheDetailOfTheOnesThatStay()
    {
        var (repo, profileId) = await RepoWithDisciplinesAsync();
        await new SetPractitionerDisciplineDetailHandler(repo, Time).HandleAsync(
            new SetPractitionerDisciplineDetailCommand(Actor, "Hatha", true, 2012, "RYT 500"), CancellationToken.None);

        var dto = await new SetPractitionerDisciplinesHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new SetPractitionerDisciplinesCommand(new(profileId), [("Hatha", "Earth"), ("Yin", "Metal")]), CancellationToken.None);

        var hatha = dto.Disciplines.Single(d => d.Name == "Hatha");
        Assert.True(hatha.IsMain);
        Assert.Equal("RYT 500", hatha.Credential);
    }

    [Fact]
    public async Task AFourthStar_IsRefused_AndNothingIsSaved()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena Kovalenko"), CancellationToken.None);
        await new SetPractitionerDisciplinesHandler(repo, new FakeDisciplineTaxonomyReader()).HandleAsync(
            new SetPractitionerDisciplinesCommand(new(created.Id),
                [("Hatha", "Earth"), ("Vinyasa", "Wood"), ("Yin", "Metal"), ("Pilates", "Earth")]), CancellationToken.None);
        var handler = new SetPractitionerDisciplineDetailHandler(repo, Time);
        foreach (var n in new[] { "Hatha", "Vinyasa", "Yin" })
            await handler.HandleAsync(new SetPractitionerDisciplineDetailCommand(Actor, n, true, null, null), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new SetPractitionerDisciplineDetailCommand(Actor, "Pilates", true, null, null), CancellationToken.None));

        Assert.Equal("practitioner.too_many_main_disciplines", ex.Message);
    }

    [Fact]
    public async Task UnknownActor_IsRefused()
    {
        var handler = new SetPractitionerDisciplineDetailHandler(new FakePractitionerProfileRepository(), Time);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new SetPractitionerDisciplineDetailCommand(PlatformActorId.New(), "Hatha", true, null, null), CancellationToken.None));

        Assert.Equal("practitioner.profile_not_found", ex.Message);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
