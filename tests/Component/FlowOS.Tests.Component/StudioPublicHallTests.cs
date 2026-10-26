using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #8485 layer 1 — the read model behind the «Зали в оренду» tile and sheet (board SpaceHalls). A hall is on the public page
// exactly when Leasing offers it; its name and seats come from the studio's own hall list, its terms from the offer.
public sealed class StudioPublicHallTests
{
    private static HallDto Hall(Guid id, string name, int capacity) => new(id, name, capacity, null, null, []);

    private static OfferedHall Offer(Guid id, long hour, long evening, ConfirmationMode mode, int freeCancelHours) =>
        new(id, hour, evening, new TimeOnly(18, 0), mode, RentalHours.AllDay, FreeForSearcher: false, freeCancelHours);

    [Fact]
    public void Compose_CarriesNameSeatsPricesModeAndTheCancellationWindow()
    {
        var light = Guid.NewGuid();

        var halls = StudioPublicHall.Compose(
            [Hall(light, "Світлий зал", 14)],
            [Offer(light, 30_000, 40_000, ConfirmationMode.Manual, 24)]);

        var hall = Assert.Single(halls);
        Assert.Equal("Світлий зал", hall.Name);
        Assert.Equal(14, hall.Seats);
        Assert.Equal(30_000, hall.HourPriceKopecks);
        Assert.Equal(40_000, hall.EveningPriceKopecks);
        Assert.Equal(ConfirmationMode.Manual, hall.Confirmation);
        Assert.Equal(24, hall.FreeCancelHours);
    }

    // The case worth guarding: a studio has halls it does NOT rent out; they must not appear, and an offer for a hall the
    // studio no longer lists must not invent a row.
    [Fact]
    public void Compose_ListsOnlyTheOfferedHalls_InTheStudiosOwnOrder()
    {
        var light = Guid.NewGuid();
        var quiet = Guid.NewGuid();
        var notForRent = Guid.NewGuid();
        var gone = Guid.NewGuid();

        var halls = StudioPublicHall.Compose(
            [Hall(light, "Світлий зал", 14), Hall(notForRent, "Склад", 5), Hall(quiet, "Камерний зал", 8)],
            [Offer(quiet, 25_000, 35_000, ConfirmationMode.Auto, 0), Offer(light, 30_000, 40_000, ConfirmationMode.Manual, 24), Offer(gone, 1, 1, ConfirmationMode.Manual, 0)]);

        Assert.Equal(["Світлий зал", "Камерний зал"], halls.Select(h => h.Name));
    }

    [Fact]
    public void AStudioWithNothingOffered_HasNoHallsSheet()
    {
        var home = new StudioPublicHome("Простір", "prostir", null, null, null, null, [], [], []);

        Assert.False(home.HasHallsSheet);
        Assert.True(home with { Halls = [new StudioPublicHall(Guid.NewGuid(), "Зал", 10, 1, 1, ConfirmationMode.Manual, 0)] } is { HasHallsSheet: true });
    }
}
