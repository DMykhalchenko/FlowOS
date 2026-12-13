using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class SetDisciplinesWelcomedHandlerTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());

    private static SetDisciplinesWelcomedHandler CreateHandler(out FakePlaceCharacteristicsRepository repo)
    {
        repo = new FakePlaceCharacteristicsRepository();
        return new SetDisciplinesWelcomedHandler(repo, new FakeDisciplineTaxonomyReader());
    }

    [Fact]
    public async Task Handle_ValidNames_PersistsDisciplines()
    {
        var handler = CreateHandler(out var repo);
        var command = new SetDisciplinesWelcomedCommand(TenantId, ["Hatha Yoga", "Vinyasa"], "admin");

        var result = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(["Hatha Yoga", "Vinyasa"], result.DisciplinesWelcomed);
    }

    [Fact]
    public async Task Handle_UnknownDisciplineName_Throws()
    {
        var handler = CreateHandler(out _);
        var command = new SetDisciplinesWelcomedCommand(TenantId, ["Unknown Discipline"], "admin");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(command, CancellationToken.None));

        Assert.Equal("place.discipline_unknown", ex.Message);
    }

    // #7670: a name the list dropped after the space chose it must not block the next choice; a new one outside the list is still refused.
    [Fact]
    public async Task Handle_ANameTheSpaceAlreadyHolds_IsKept_AndANewUnknownOneIsStillRefused()
    {
        var handler = CreateHandler(out var repo);
        var held = await repo.GetOrCreateAsync(TenantId, CancellationToken.None);
        held.SetDisciplinesWelcomed(["Dropped Name"], "admin", new DateTimeOffset(2026, 9, 30, 0, 0, 0, TimeSpan.Zero));

        var result = await handler.HandleAsync(new SetDisciplinesWelcomedCommand(TenantId, ["Dropped Name", "Vinyasa"], "admin"), CancellationToken.None);

        Assert.Equal(["Dropped Name", "Vinyasa"], result.DisciplinesWelcomed);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new SetDisciplinesWelcomedCommand(TenantId, ["Dropped Name", "Another"], "admin"), CancellationToken.None));
        Assert.Equal("place.discipline_unknown", ex.Message);
    }

    [Fact]
    public async Task Handle_EmptyList_ClearsDisciplines()
    {
        var handler = CreateHandler(out _);
        var command = new SetDisciplinesWelcomedCommand(TenantId, [], "admin");

        var result = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Empty(result.DisciplinesWelcomed);
    }
}
