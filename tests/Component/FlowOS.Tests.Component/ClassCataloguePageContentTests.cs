// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Platform;
using BbTenantId = FlowOS.BuildingBlocks.Domain.Tenancy.TenantId;

namespace FlowOS.Tests.Component;

// #9976 layer 4 — what a catalogue page shows is exactly the placed classes of its target, in time order, with the figures its opening sentence is made of.
public sealed class ClassCataloguePageContentTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 10, 16, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly ListablePlaceRef Place = new(new BbTenantId(Tenant), "syntez", "Синтез", "вул. Хорива, 3", "Київ");

    private static ClassCataloguePlaced Placed(string city, string group, int hours, Guid? teacher, long? price = 30_000, string title = "Клас", ListablePlaceRef? place = null) =>
        new(city, group, new PublicSlotDto(Guid.NewGuid(), Tenant, title, Start.AddHours(hours), Start.AddHours(hours + 1), 10, "Teacher", teacher, "Vinyasa", null, price), place ?? Place);

    [Fact]
    public void ACityPage_HoldsEveryGroupOfTheCity_AndAGroupPageOnlyItsOwn()
    {
        var teacher = Guid.NewGuid();
        var all = new[] { Placed("kyiv", "yoga", 1, teacher), Placed("kyiv", "dance", 2, teacher), Placed("lviv", "yoga", 3, teacher) };

        Assert.Equal(2, ClassCataloguePageContent.For(new ClassCatalogueTarget("kyiv", null), all).Rows.Count);
        Assert.Single(ClassCataloguePageContent.For(new ClassCatalogueTarget("kyiv", "yoga"), all).Rows);
        Assert.Empty(ClassCataloguePageContent.For(new ClassCatalogueTarget("lviv", "dance"), all).Rows);
    }

    [Fact]
    public void Rows_AreInTimeOrder_AndCarryTheirSpaceStreetAndPrice()
    {
        var all = new[] { Placed("kyiv", "yoga", 5, null, title: "Пізно"), Placed("kyiv", "yoga", 1, null, 25_000, "Рано") };

        var page = ClassCataloguePageContent.For(new ClassCatalogueTarget("kyiv", "yoga"), all);

        Assert.Equal(["Рано", "Пізно"], page.Rows.Select(r => r.Title));
        Assert.Equal("Синтез", page.Rows[0].SpaceName);
        Assert.Equal("вул. Хорива, 3", page.Rows[0].Street);
        Assert.Equal(25_000, page.MinPriceKopecks);
    }

    // #11449 — two classes of one title at one start (two halls, one hour) keep one order whatever order the source returned them in.
    [Fact]
    public void ClassesOfOneTitleAndStart_AreInTheOrderOfTheirId()
    {
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).OrderByDescending(id => id).ToArray();
        var all = ids.Select(id => new ClassCataloguePlaced("kyiv", "yoga",
            new PublicSlotDto(id, Tenant, "Клас", Start, Start.AddHours(1), 10, "Teacher", null, "Vinyasa", null, 30_000), Place)).ToArray();

        var page = ClassCataloguePageContent.For(new ClassCatalogueTarget("kyiv", "yoga"), all);

        Assert.Equal(ids.Order(), page.Rows.Select(r => r.SlotId));
    }

    [Fact]
    public void TheFigures_CountDistinctTeachersAndSpaces_AndTheCheapestPaidClass()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var other = new ListablePlaceRef(new BbTenantId(Guid.NewGuid()), "line", "Лінія", null, "Київ");
        var all = new[] { Placed("kyiv", "yoga", 1, a, 30_000), Placed("kyiv", "yoga", 2, a, 0), Placed("kyiv", "yoga", 3, b, 20_000, place: other) };

        var page = ClassCataloguePageContent.For(new ClassCatalogueTarget("kyiv", "yoga"), all);

        Assert.Equal(2, page.Teachers);
        Assert.Equal(2, page.Spaces);
        Assert.Equal(20_000, page.MinPriceKopecks);
    }

    [Fact]
    public void AClassWithNoPlace_IsOnline_AndNamesNoSpace()
    {
        var online = new ClassCataloguePlaced("online", "yoga", new PublicSlotDto(Guid.NewGuid(), null, "Нідра", Start, Start.AddHours(1), 10, "T", Guid.NewGuid(), "Vinyasa", null, 15_000, Format: "Online"), null);

        var row = Assert.Single(ClassCataloguePageContent.For(new ClassCatalogueTarget("online", "yoga"), [online]).Rows);

        Assert.True(row.Online);
        Assert.Null(row.SpaceSlug);
    }

    [Fact]
    public void TheRootPage_HasNoRows()
    {
        var page = ClassCataloguePageContent.For(new ClassCatalogueTarget(null, null), [Placed("kyiv", "yoga", 1, null)]);

        Assert.Empty(page.Rows);
    }

    [Fact]
    public void ARowCarriesItsTeachersProfileSlug_AndTheSeatsAndTrialOfItsClass()
    {
        var placed = Placed("kyiv", "yoga", 1, Guid.NewGuid()) with { TeacherSlug = "maria-bondar", FreeSeats = 3, TrialKopecks = 15_000 };

        var row = Assert.Single(ClassCataloguePageContent.For(new ClassCatalogueTarget("kyiv", "yoga"), [placed]).Rows);

        Assert.Equal("maria-bondar", row.TeacherSlug);
        Assert.Equal(3, row.FreeSeats);
        Assert.Equal(15_000, row.TrialKopecks);
    }
}
