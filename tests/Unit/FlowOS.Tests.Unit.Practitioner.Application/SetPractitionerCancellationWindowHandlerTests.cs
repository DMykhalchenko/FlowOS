using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #6311 — the teacher's own cancellation window for bookings on their venue-less classes.
public sealed class SetPractitionerCancellationWindowHandlerTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();

    private static async Task<FakePractitionerProfileRepository> RepoWithProfileAsync()
    {
        var repo = new FakePractitionerProfileRepository();
        await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena Kovalenko"), CancellationToken.None);
        return repo;
    }

    [Fact]
    public async Task SetsTheWindow_AndReturnsItOnTheDto()
    {
        var repo = await RepoWithProfileAsync();

        var dto = await new SetPractitionerCancellationWindowHandler(repo)
            .HandleAsync(new SetPractitionerCancellationWindowCommand(Actor, 12), CancellationToken.None);

        Assert.Equal(12, dto.CancellationWindowHours);
        Assert.True(repo.SaveChangesCalled);
    }

    [Fact]
    public async Task NegativeWindow_IsRefused_AndNothingIsSaved()
    {
        var repo = await RepoWithProfileAsync();
        var handler = new SetPractitionerCancellationWindowHandler(repo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new SetPractitionerCancellationWindowCommand(Actor, -2), CancellationToken.None));

        Assert.Equal("practitioner.invalid_cancellation_window", ex.Message);
        var stored = await repo.FindByActorAsync(Actor, CancellationToken.None);
        Assert.Equal(4, stored!.CancellationWindowHours);
    }

    [Fact]
    public async Task UnknownActor_IsRefused()
    {
        var handler = new SetPractitionerCancellationWindowHandler(new FakePractitionerProfileRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new SetPractitionerCancellationWindowCommand(PlatformActorId.New(), 6), CancellationToken.None));

        Assert.Equal("practitioner.profile_not_found", ex.Message);
    }
}
