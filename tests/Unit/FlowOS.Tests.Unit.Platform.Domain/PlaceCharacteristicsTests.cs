using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Places;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class PlaceCharacteristicsTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());

    [Fact]
    public void SetDisciplinesWelcomed_ValidDisciplines_Persisted()
    {
        var characteristics = PlaceCharacteristics.Create(TenantId);
        var names = new[] { "Hatha Yoga", "Vinyasa" };

        characteristics.SetDisciplinesWelcomed(names, "admin", DateTimeOffset.UtcNow);

        Assert.Equal(names, characteristics.DisciplinesWelcomed);
    }

    [Fact]
    public void SetDisciplinesWelcomed_EmptyList_IsValid()
    {
        var characteristics = PlaceCharacteristics.Create(TenantId);

        characteristics.SetDisciplinesWelcomed([], "admin", DateTimeOffset.UtcNow);

        Assert.Empty(characteristics.DisciplinesWelcomed);
        Assert.Single(characteristics.DomainEvents);
        Assert.IsType<DisciplinesWelcomedUpdated>(characteristics.DomainEvents.Single());
    }

    [Fact]
    public void SetDisciplinesWelcomed_RaisesDisciplinesWelcomedUpdatedEvent()
    {
        var characteristics = PlaceCharacteristics.Create(TenantId);
        var names = new[] { "Yin" };

        characteristics.SetDisciplinesWelcomed(names, "admin", DateTimeOffset.UtcNow);

        var ev = Assert.Single(characteristics.DomainEvents);
        var updated = Assert.IsType<DisciplinesWelcomedUpdated>(ev);
        Assert.Equal(TenantId, updated.TenantId);
        Assert.Equal(names, updated.DisciplinesWelcomed);
    }

    [Fact]
    public void SetDisciplinesWelcomed_ReplacesExistingList()
    {
        var characteristics = PlaceCharacteristics.Create(TenantId);
        characteristics.SetDisciplinesWelcomed(["Hatha Yoga"], "admin", DateTimeOffset.UtcNow);

        characteristics.SetDisciplinesWelcomed(["Vinyasa", "Yin"], "admin", DateTimeOffset.UtcNow);

        Assert.Equal(["Vinyasa", "Yin"], characteristics.DisciplinesWelcomed);
    }
}
