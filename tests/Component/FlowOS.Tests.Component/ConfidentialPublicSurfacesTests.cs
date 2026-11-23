// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #7673 (D52-X10 Q3, D49-D12) — the public side of a confidential class is one bit, «Є місця» / «Запис закрито», and no number of seats, on the classes list row and on the facts of the booking page.
public sealed class ConfidentialPublicSurfacesTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = new(2031, 1, 6, 10, 0, 0, TimeSpan.Zero);

    private static PublicClassSlot Slot(bool confidential, int booked) =>
        new(Guid.NewGuid(), "Група підтримки", Start, Start.AddHours(1), 4, booked, PublicClassStatus.Open, 0, Confidential: confidential);

    [Fact]
    public void AConfidentialClassRow_SaysOneBit_NotANumberOfSeats()
    {
        // The producer has collapsed the count: 0 booked while a seat is left. A capacity of 4 would otherwise read «4 місця» in the line (few places).
        var cut = Render<PublicClassRow>(p => p.Add(x => x.Slot, Slot(confidential: true, booked: 0)).Add(x => x.Slug, "space").Add(x => x.Wide, true));

        Assert.Equal("Seats available", cut.Find(".pcr-seats").TextContent.Trim());
    }

    [Fact]
    public void AConfidentialClassRow_NarrowLine_NamesNoSeatsEvenWhenFewAreLeft()
    {
        var cut = Render<PublicClassRow>(p => p.Add(x => x.Slot, Slot(confidential: true, booked: 0)).Add(x => x.Slug, "space"));

        Assert.Empty(cut.FindAll(".pcr-who"));
    }

    [Fact]
    public void AFullConfidentialClassRow_SaysTheClosedBit()
    {
        var cut = Render<PublicClassRow>(p => p.Add(x => x.Slot, Slot(confidential: true, booked: 4)).Add(x => x.Slug, "space").Add(x => x.Wide, true));

        Assert.Equal("Booking closed", cut.Find(".pcr-seats").TextContent.Trim());
    }

    [Fact]
    public void AnOrdinaryClassRow_StillSaysTheNumberOfSeats()
    {
        var cut = Render<PublicClassRow>(p => p.Add(x => x.Slot, Slot(confidential: false, booked: 1)).Add(x => x.Slug, "space").Add(x => x.Wide, true));

        Assert.Contains("3", cut.Find(".pcr-seats").TextContent);
    }

    [Fact]
    public void TheFacts_OfAConfidentialClass_DrawTheBitInPlaceOfTheFill()
    {
        var cut = Render<FlowEventFacts>(p => p
            .Add(x => x.StartUtc, Start).Add(x => x.EndUtc, Start.AddHours(1)).Add(x => x.Booked, 0).Add(x => x.Capacity, 4)
            .Add(x => x.ConfidentialText, "Seats available"));

        Assert.Equal("Seats available", cut.Find(".fef-fill").TextContent.Trim());
        Assert.Empty(cut.FindAll(".fef-fill .fdots, .fef-fill svg"));
    }
}
