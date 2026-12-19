// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Integrations.Application.PowerSchedule;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Places;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using CataloguePage = FlowOS.Web.Components.Pages.Public.ClassCataloguePage;

namespace FlowOS.Tests.Component;

// #13234, D52-C16b and DEC-409 — what a catalogue row says beyond the seats: the queue of a full class, the conditions the space marked, the planned outage.
public sealed class ClassCatalogueRowFactsTests : FlowOSTestContext
{
    private static readonly JsonCityReference Cities = JsonCityReference.FromJson(
        """{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] } ] }""");

    private static readonly DateTimeOffset Start = new(2026, 11, 14, 16, 0, 0, TimeSpan.Zero);

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;

    public ClassCatalogueRowFactsTests() => CultureInfo.CurrentUICulture = new CultureInfo("uk");

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private static ClassCatalogueRow Row(int? free = 8, bool online = false) =>
        new(Guid.NewGuid(), Start, Start.AddMinutes(75), "Віньяса", "yoga", "Марія", online ? null : "prostir", online ? null : "Простір",
            online ? null : "вул. Хорива, 3", 30_000, online, "Vinyasa", FreeSeats: free);

    private IRenderedComponent<CataloguePage> Render(params ClassCatalogueRow[] rows)
    {
        var target = new ClassCatalogueTarget("kyiv", "yoga");
        var client = Substitute.For<IClassCatalogueClient>();
        client.GetPageAsync(target, Arg.Any<CancellationToken>()).Returns(new ClassCataloguePageContent(target, rows, 1, 1, 30_000));
        client.GetPlacedAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ClassCataloguePlaced>>([]));
        var resolved = new ClassCatalogueResolution(target, ClassCataloguePageState.Indexable, 12, 4);
        var resolver = Substitute.For<IClassCatalogueResolver>();
        resolver.ResolveAsync(target, Arg.Any<CancellationToken>()).Returns(resolved);
        resolver.ResolveAllAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ClassCatalogueResolution>>([resolved]));
        Services.AddSingleton<ICityReference>(Cities);
        Services.AddSingleton(client);
        Services.AddSingleton(resolver);

        return Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));
    }

    [Theory]
    [InlineData(0, "повно")]
    [InlineData(1, "черга · 1")]
    [InlineData(3, "черга · 3")]
    [InlineData(4, "є черга")]
    public void AFullClass_CountsAQueueOfUpToThree_AndOnlyNamesALongerOne(int queue, string said)
    {
        var cut = Render(Row(free: 0) with { QueueLength = queue });

        Assert.Equal(said, cut.Find(".cc-seats").TextContent.Trim());
        Assert.Equal("У чергу", cut.Find(".cc-book--queue").TextContent.Trim());
    }

    [Fact]
    public void AFullClassThatKeepsNoQueue_SaysItIsFull_AndOffersNone()
    {
        var cut = Render(Row(free: 0) with { TakesQueue = false });

        Assert.Equal("повно", cut.Find(".cc-seats").TextContent.Trim());
        Assert.Empty(cut.FindAll(".cc-book"));
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void OneOrTwoSeatsLeft_AreMarked(int free, bool marked) =>
        Assert.Equal(marked, Render(Row(free)).Find(".cc-seats").ClassList.Contains("cc-seats--low"));

    [Fact]
    public void ARow_SaysHowLongTheClassLasts_AndAnOnlineOneThatItIsOnline()
    {
        var cut = Render(Row(), Row(online: true));

        Assert.Equal(["75 хв", "онлайн"], cut.FindAll(".cc-dur").Select(d => d.TextContent.Trim()));
    }

    [Fact]
    public void WhatTheSpaceMarkedAndThePlannedOutage_AreOnTheRow_AndExplainedUnderTheList()
    {
        var cut = Render(Row() with { HasShelter = true, HasGenerator = true, PowerWindows = "18:00–22:00" });

        Assert.Equal(["Є укриття", "Є генератор"], cut.FindAll(".cc-row .cc-mark").Select(m => m.GetAttribute("aria-label")));
        Assert.Equal("Світло: за графіком не буде 18:00–22:00", cut.Find(".cc-power").TextContent.Trim());
        Assert.Contains("укриття", cut.Find(".cc-legend").TextContent, StringComparison.Ordinal);
        Assert.Equal(PowerScheduleSource.Url, cut.Find(".cc-legend a.cc-source").GetAttribute("href"));
    }

    [Fact]
    public void ASpaceThatMarkedNothing_HasNoIconAndNoLegend()
    {
        var cut = Render(Row());

        Assert.Single(cut.FindAll(".cc-row"));
        Assert.Empty(cut.FindAll(".cc-mark"));
        Assert.Empty(cut.FindAll(".cc-power"));
        Assert.Empty(cut.FindAll(".cc-legend"));
    }

    [Theory]
    [InlineData(true, "InPerson", "00:00–24:00")]
    [InlineData(false, "InPerson", null)]
    [InlineData(true, "Online", null)]
    public async Task TheOutageWindow_IsReadOnlyForAClassInItsPremises_WithTheFlagOn(bool flagOn, string format, string? windows)
    {
        var tenant = Guid.NewGuid();
        var characteristics = PlaceCharacteristics.Create(new TenantId(tenant));
        characteristics.SetPowerOutageQueue("GPV3.1", "owner", Start);
        characteristics.SetAmenities([PlaceAmenity.Plain("power.generator"), PlaceAmenity.Plain(PlaceAmenity.ShelterKey)], [], "owner", Start);
        var places = Substitute.For<IPlaceCharacteristicsRepository>();
        places.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<PlaceCharacteristics?>(characteristics));
        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.IntegrationsPowerSchedule).Returns(flagOn);
        var snapshots = Substitute.For<IPowerScheduleSnapshots>();
        snapshots.Get("kyiv").Returns(new PowerRegionSchedule("kyiv", Start.AddHours(-1), new Dictionary<DateOnly, IReadOnlyDictionary<string, IReadOnlyList<PowerOutageWindow>>>
        {
            [PowerOutageWindowReader.LocalDate(Start)] = new Dictionary<string, IReadOnlyList<PowerOutageWindow>> { ["GPV3.1"] = [new PowerOutageWindow(0, 24 * 60)] },
        }, ["GPV3.1"]));
        await using var services = new ServiceCollection()
            .AddSingleton(places)
            .AddSingleton(flags)
            .AddSingleton<ICityReference>(Cities)
            .AddSingleton(new PowerOutageWindowReader(snapshots, new ClockAt(Start)))
            .BuildServiceProvider();
        var slot = new PublicSlotDto(Guid.NewGuid(), tenant, "Class", Start, Start.AddHours(1), 10, null, null, "Vinyasa", null, 30_000, null, "Class", format);
        var placed = new ClassCataloguePlaced("kyiv", "yoga", slot, new ListablePlaceRef(new TenantId(tenant), "prostir", "Простір", "вул. Хорива, 3", "Київ"));
        var placement = new ClassCataloguePlacement(new ClassCatalogueSupply(Start, Start.AddDays(14), [], 0, 0, new Dictionary<string, int>(), []), [placed]);

        var added = (await ClassCataloguePlaceFacts.AddAsync(services, placement, CancellationToken.None)).Classes.Single();

        Assert.Equal(windows, added.PowerWindows);
        Assert.Equal(format != "Online", added.HasGenerator);
        Assert.Equal(format != "Online", added.HasShelter);
    }

    [Fact]
    public async Task TheQueue_IsCountedForAFullClassThatGivesNumbers_AndForNoOther()
    {
        var tenant = Guid.NewGuid();
        ClassCataloguePlaced Placed(int? free, bool confidential = false) =>
            new("kyiv", "yoga", new PublicSlotDto(Guid.NewGuid(), tenant, "Class", Start, Start.AddHours(1), 10, null, null, "Vinyasa", null, 30_000, null, "Class", "InPerson") { Confidential = confidential }, null) { FreeSeats = free };
        var full = Placed(0);
        var open = Placed(2);
        var quiet = Placed(0, confidential: true);
        WaitlistEntry Entry(ClassCataloguePlaced c, int position) =>
            WaitlistEntry.Join(
                new TenantId(tenant), ClientId.New(), new SlotId(c.Slot.SlotId), bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
                slotStatusIsBookingOpen: true, position, Start, Start.AddDays(-1), bookerHasActiveBooking: false);
        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WaitlistEntry>>([Entry(full, 1), Entry(full, 2)]));
        await using var services = new ServiceCollection().AddSingleton(waitlist).BuildServiceProvider();
        var placement = new ClassCataloguePlacement(new ClassCatalogueSupply(Start, Start.AddDays(14), [], 0, 0, new Dictionary<string, int>(), []), [full, open, quiet]);

        var counted = (await ClassCatalogueClient.WithQueueAsync(services, placement, CancellationToken.None)).Classes;

        Assert.Equal([2, 0, 0], counted.Select(c => c.QueueLength));
        await waitlist.Received(1).GetBySlotIdsAsync(
            Arg.Is<IReadOnlyCollection<SlotId>>(ids => ids.Single().Value == full.Slot.SlotId), Arg.Any<CancellationToken>());
    }

    private sealed class ClockAt(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
