using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Seeding;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #3724 — the same shape as #3721/#3653, one level down: the reference hall's equipment, photo and
// disciplines-welcomed used to be set only inside ProvisionIdentityAsync, so a fact added to this seed
// after `syntez` already existed on staging never reached it. Capacity is deliberately excluded — see
// ReferenceSyntezScenario's class-level comment — so these tests never assert a capacity change.
public class ReferenceSyntezHallTopUpTests
{
    private const string SeededEquipment = "Килимки · чаша · дошка з цвяхами · чайна церемонія";
    private const string SeededPhoto = "/media/seeded-hall-photo";

    private static Hall NewHall(string? equipment = null, string? photoUrl = null, IReadOnlyList<string>? disciplinesWelcomed = null) =>
        Hall.Create(TenantId.New(), "Головний зал", 12, equipment, photoUrl, disciplinesWelcomed);

    [Fact]
    public void TopUp_AFreshHall_CarriesEveryFieldTheSeedOwns()
    {
        var command = ReferenceSyntezScenario.HallTopUpFor(NewHall(), SeededPhoto);

        Assert.NotNull(command);
        Assert.Equal(SeededEquipment, command.Equipment);
        Assert.Equal(SeededPhoto, command.PhotoUrl);
        Assert.Equal(["Hatha"], command.DisciplinesWelcomed);
    }

    [Fact]
    public void TopUp_AHallMissingOnlyThePhoto_FillsIt()
    {
        var hall = NewHall(equipment: SeededEquipment, photoUrl: null, disciplinesWelcomed: ["Hatha"]);

        var command = ReferenceSyntezScenario.HallTopUpFor(hall, SeededPhoto);

        Assert.NotNull(command);
        Assert.Equal(SeededPhoto, command.PhotoUrl);
        Assert.Equal(SeededEquipment, command.Equipment);
    }

    [Fact]
    public void TopUp_AnEquipmentListTheHostSet_IsNeverOverwritten()
    {
        var hostsEquipment = "Блоки, ремені, пледи";
        var hall = NewHall(equipment: hostsEquipment, photoUrl: SeededPhoto, disciplinesWelcomed: ["Hatha"]);

        var command = ReferenceSyntezScenario.HallTopUpFor(hall, SeededPhoto);

        Assert.Null(command);
    }

    [Fact]
    public void TopUp_ADisciplineListTheHostSet_IsNeverOverwritten()
    {
        var hall = NewHall(equipment: SeededEquipment, photoUrl: SeededPhoto, disciplinesWelcomed: ["Vinyasa", "Yin"]);

        var command = ReferenceSyntezScenario.HallTopUpFor(hall, SeededPhoto);

        Assert.Null(command);
    }

    [Fact]
    public void TopUp_AHallThatNeedsNothing_WritesNothing()
    {
        var hall = NewHall(equipment: SeededEquipment, photoUrl: SeededPhoto, disciplinesWelcomed: ["Hatha"]);

        Assert.Null(ReferenceSyntezScenario.HallTopUpFor(hall, SeededPhoto));
    }

    // No seeded photo could be uploaded (e.g. the asset is absent) and the hall has none either — top-up
    // must not fabricate a URL out of a null.
    [Fact]
    public void TopUp_NoPhotoAvailableAndNoneStored_WritesNothingForPhoto()
    {
        var hall = NewHall(equipment: SeededEquipment, photoUrl: null, disciplinesWelcomed: ["Hatha"]);

        var command = ReferenceSyntezScenario.HallTopUpFor(hall, hallPhotoIfMissing: null);

        Assert.Null(command);
    }

    // Capacity is passed through untouched even when a top-up fires for another field — this seed never
    // writes a new capacity value (see class-level comment on ReferenceSyntezScenario).
    [Fact]
    public void TopUp_CarriesTheHostsCapacityThroughUnchanged()
    {
        var hall = Hall.Create(TenantId.New(), "Головний зал", 20, SeededEquipment, null, ["Hatha"]);

        var command = ReferenceSyntezScenario.HallTopUpFor(hall, SeededPhoto);

        Assert.NotNull(command);
        Assert.Equal(20, command.Capacity);
    }
}
