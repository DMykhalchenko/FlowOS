using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

public sealed class PractitionerProfileHandlerTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();

    [Fact]
    public async Task CreatePractitionerProfile_ReturnsDto_AndPersists()
    {
        var repo = new FakePractitionerProfileRepository();
        var handler = new CreatePractitionerProfileHandler(repo);

        var dto = await handler.HandleAsync(
            new CreatePractitionerProfileCommand(Actor, "Olena Kovalenko"),
            CancellationToken.None);

        Assert.Equal("Olena Kovalenko", dto.DisplayName);
        Assert.Equal("Draft", dto.Status);
        Assert.True(repo.SaveChangesCalled);
    }

    [Fact]
    public async Task ActivatePractitionerProfile_WithDiscipline_ReturnsActive()
    {
        var repo = new FakePractitionerProfileRepository();
        var profileDto = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);

        await new AddDisciplineHandler(repo)
            .HandleAsync(new AddDisciplineCommand(
                PractitionerProfileId.From(profileDto.Id), "Hatha Yoga", "Yoga"),
                CancellationToken.None);

        var result = await new ActivatePractitionerProfileHandler(repo)
            .HandleAsync(new ActivatePractitionerProfileCommand(
                PractitionerProfileId.From(profileDto.Id)),
                CancellationToken.None);

        Assert.Equal("Active", result.Status);
    }

    [Fact]
    public async Task ActivatePractitionerProfile_ProfileNotFound_Throws()
    {
        var repo = new FakePractitionerProfileRepository();
        var handler = new ActivatePractitionerProfileHandler(repo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new ActivatePractitionerProfileCommand(PractitionerProfileId.New()),
                CancellationToken.None));

        Assert.Equal("practitioner.profile_not_found", ex.Message);
    }

    [Fact]
    public async Task AddDiscipline_AppendsToProfile()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);

        var result = await new AddDisciplineHandler(repo)
            .HandleAsync(new AddDisciplineCommand(
                PractitionerProfileId.From(created.Id), "Vinyasa", "Yoga"),
                CancellationToken.None);

        Assert.Contains(result.Disciplines, d => d.Name == "Vinyasa");
    }

    [Fact]
    public async Task RemoveDiscipline_RemovesFromProfile()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        var id = PractitionerProfileId.From(created.Id);
        await new AddDisciplineHandler(repo)
            .HandleAsync(new AddDisciplineCommand(id, "Hatha Yoga", "Yoga"), CancellationToken.None);

        var result = await new RemoveDisciplineHandler(repo)
            .HandleAsync(new RemoveDisciplineCommand(id, "Hatha Yoga", "Yoga"), CancellationToken.None);

        Assert.DoesNotContain(result.Disciplines, d => d.Name == "Hatha Yoga");
    }

    [Fact]
    public async Task GetPractitionerProfile_ReturnsNull_ForUnknownId()
    {
        var repo = new FakePractitionerProfileRepository();
        var handler = new GetPractitionerProfileHandler(repo);

        var result = await handler.HandleAsync(
            new GetPractitionerProfileQuery(PractitionerProfileId.New()),
            CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetPractitionersByDiscipline_ReturnsMatchingProfiles()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        await new AddDisciplineHandler(repo)
            .HandleAsync(new AddDisciplineCommand(
                PractitionerProfileId.From(created.Id), "Hatha Yoga", "Yoga"),
                CancellationToken.None);

        var results = await new GetPractitionersByDisciplineHandler(repo)
            .HandleAsync(new GetPractitionersByDisciplineQuery("Hatha Yoga"), CancellationToken.None);

        Assert.Single(results);
    }
}
