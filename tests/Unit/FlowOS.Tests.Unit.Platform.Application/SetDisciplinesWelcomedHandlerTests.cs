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

    [Fact]
    public async Task Handle_EmptyList_ClearsDisciplines()
    {
        var handler = CreateHandler(out _);
        var command = new SetDisciplinesWelcomedCommand(TenantId, [], "admin");

        var result = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Empty(result.DisciplinesWelcomed);
    }
}
