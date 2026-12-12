// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Embed;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #7250 — what the framed booking page is given to draw. Null is ONE answer for every reason the widget
// must not exist for a visitor, and a listed class is always one a visitor could book right now.
public sealed class BookingWidgetClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 10, 9, 0, 0, TimeSpan.Zero);
    private const string Slug = "sintez";

    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IBookingWidgetSettingsRepository _settings = Substitute.For<IBookingWidgetSettingsRepository>();
    private readonly IProEntitlementQuery _pro = Substitute.For<IProEntitlementQuery>();
    private readonly IPublicScheduleClient _schedule = Substitute.For<IPublicScheduleClient>();
    private readonly IReleaseFlagGate _flags = Substitute.For<IReleaseFlagGate>();
    private readonly Tenant _tenant = Tenant.Create(TenantId.New(), "Sintez", Slug);
    private IReadOnlyList<PublicClassSlot> _slots = [];

    public BookingWidgetClientTests()
    {
        _flags.IsEnabled(ReleaseFlags.BookingEmbedWidget).Returns(true);
        _tenants.FindBySlugAsync(Slug, Arg.Any<CancellationToken>()).Returns(_tenant);
        _pro.IsProAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(true);
        _schedule.GetPublicCalendarAsync(Slug, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(_ => ((string?)"Sintez", _slots, TrialClassPolicyResult.Disabled));
    }

    private BookingWidgetClient Build()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_tenants);
        services.AddSingleton(_settings);
        services.AddSingleton(_pro);
        services.AddSingleton(_schedule);
        services.AddSingleton(_flags);
        services.AddSingleton(Substitute.For<FlowOS.BuildingBlocks.Application.Entitlements.IPlanQuotaQuery>());
        services.AddScoped<FlowOS.Modules.Booking.Application.Quotas.WidgetSiteQuota>();
        services.AddScoped<GetBookingWidgetSettingsQueryHandler>();
        return new BookingWidgetClient(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), _flags, new FixedClock(Now));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static PublicClassSlot Slot(
        string title, double hoursFromNow, int booked = 0, int capacity = 10,
        PublicClassStatus status = PublicClassStatus.Open, string eventType = "Class", string format = "InPerson") =>
        new(Guid.NewGuid(), title, Now.AddHours(hoursFromNow), Now.AddHours(hoursFromNow + 1), capacity, booked, status,
            PriceKopecks: 35000, InstructorName: "Olena", InstructorId: Guid.NewGuid(), Discipline: "yoga",
            TeacherAvatarRef: "avatars/olena.webp", EventType: eventType, Format: format);

    [Fact]
    public async Task WhileTheReleaseFlagIsOff_ThereIsNoWidget_AndNothingIsRead()
    {
        _flags.IsEnabled(ReleaseFlags.BookingEmbedWidget).Returns(false);

        Assert.Null(await Build().GetAsync(Slug, CancellationToken.None));
        await _tenants.DidNotReceive().FindBySlugAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // #7636 / DEC-342 item 2 — what a button on a site narrows the panel to is applied on the read.
    private static readonly Guid LightHall = Guid.NewGuid();
    private static readonly Guid SmallHall = Guid.NewGuid();
    private static readonly Guid Olena = Guid.NewGuid();
    private static readonly Guid Maria = Guid.NewGuid();

    private void ThreeClasses() =>
        _slots =
        [
            Slot("Morning hatha", 3) with { HallId = LightHall, InstructorId = Olena, Discipline = "yoga" },
            Slot("Evening vinyasa", 5) with { HallId = LightHall, InstructorId = Maria, Discipline = "yoga" },
            Slot("Pilates", 7) with { HallId = SmallHall, InstructorId = Maria, Discipline = "pilates" },
        ];

    [Fact]
    public async Task AHallFilter_ListsOnlyThatHallsClasses()
    {
        ThreeClasses();

        var view = await Build().GetAsync(Slug, CancellationToken.None, new BookingWidgetFilter(Hall: LightHall.ToString()));

        Assert.Equal(["Morning hatha", "Evening vinyasa"], view!.Classes.Select(c => c.Title));
    }

    [Fact]
    public async Task ATeacherAndADisciplineFilter_NarrowTogether()
    {
        ThreeClasses();

        var view = await Build().GetAsync(Slug, CancellationToken.None, new BookingWidgetFilter(Teacher: Maria.ToString(), Discipline: "YOGA"));

        Assert.Equal("Evening vinyasa", Assert.Single(view!.Classes).Title);
    }

    [Theory]
    [InlineData("not-an-id")]
    [InlineData("00000000-0000-0000-0000-000000000001")]
    public async Task AHallThatNamesNothingTheStudioHas_ListsNothing_NotTheWholeSchedule(string hall)
    {
        ThreeClasses();

        var view = await Build().GetAsync(Slug, CancellationToken.None, new BookingWidgetFilter(Hall: hall));

        Assert.Empty(view!.Classes);
    }

    [Fact]
    public async Task NoFilter_ListsEveryClass()
    {
        ThreeClasses();

        Assert.Equal(3, (await Build().GetAsync(Slug, CancellationToken.None))!.Classes.Count);
        Assert.Equal(3, (await Build().GetAsync(Slug, CancellationToken.None, new BookingWidgetFilter()))!.Classes.Count);
    }

    [Fact]
    public async Task AnUnknownSlug_HasNoWidget() =>
        Assert.Null(await Build().GetAsync("no-such-studio", CancellationToken.None));

    [Fact]
    public async Task AStudioNotOnPro_HasNoWidget_AndItsScheduleIsNotRead()
    {
        _pro.IsProAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(false);

        Assert.Null(await Build().GetAsync(Slug, CancellationToken.None));
        await _schedule.DidNotReceive().GetPublicCalendarAsync(
            Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    // D52-X66 (#12216): with Release.Platform.ProLimits on the widget serves every studio, whatever its plan.
    [Fact]
    public async Task AStudioNotOnPro_HasItsWidget_WhileTheLimitsAreOn()
    {
        _pro.IsProAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(false);
        _flags.IsEnabled(ReleaseFlags.PlatformProLimits).Returns(true);

        Assert.NotNull(await Build().GetAsync(Slug, CancellationToken.None));
    }

    [Fact]
    public async Task ASuspendedStudio_HasNoWidget()
    {
        _tenant.Suspend("operator", "Suspended for the widget client test.", Now);

        Assert.Null(await Build().GetAsync(Slug, CancellationToken.None));
    }

    [Fact]
    public async Task AStudioWhoseBookingHasNotOpenedYet_HasNoWidget()
    {
        _tenant.SetBookingOpensAt(Now.AddDays(3));

        Assert.Null(await Build().GetAsync(Slug, CancellationToken.None));
    }

    [Fact]
    public async Task TheView_CarriesTheStudiosColourInkAndFirstStep()
    {
        var settings = BookingWidgetSettings.Create(_tenant.Id, Now);
        settings.SetColour(WidgetColour.Parse("#c08a7a"), Now);
        settings.SetFirstStep(WidgetFirstStep.Teacher, Now);
        _settings.FindByTenantAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(settings);

        var view = await Build().GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal(("sintez", "Sintez", "#c08a7a", WidgetColour.DarkInk, WidgetFirstStep.Teacher),
            (view.Slug, view.StudioName, view.ColourHex, view.InkHex, view.FirstStep));
    }

    // D30-K2 (#7516, DEC-288) — the keys are the space's accent; a colour set in the widget's own settings overrides it.
    [Fact]
    public async Task TheSpacesAccent_ColoursTheKeys_WhenTheWidgetHasNoColourOfItsOwn()
    {
        _tenant.SetAccent("#3d5a80");

        var view = await Build().GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal("#3d5a80", view.ColourHex);
        Assert.True(WidgetColour.Contrast(view.ColourHex, view.InkHex) >= WidgetColour.MinimumContrast);
    }

    [Fact]
    public async Task AColourSetInTheWidget_WinsOverTheSpacesAccent()
    {
        _tenant.SetAccent("#3d5a80");
        var settings = BookingWidgetSettings.Create(_tenant.Id, Now);
        settings.SetColour(WidgetColour.Parse("#c08a7a"), Now);
        _settings.FindByTenantAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(settings);

        var view = await Build().GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal(("#c08a7a", WidgetColour.DarkInk), (view.ColourHex, view.InkHex));
    }

    [Fact]
    public async Task ASpaceWithNoAccent_KeepsTheWidgetsDefaultColour()
    {
        var view = await Build().GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal((WidgetColour.Default.Hex, WidgetColour.Default.InkHex), (view.ColourHex, view.InkHex));
    }

    // The control: a grey that the space's own rule accepts (4.9 : 1 on its light ink) and the widget's does NOT (4.2 : 1 on the widget's light ink, 3.3 on the dark) must not become the key's fill.
    [Fact]
    public async Task AnAccentTheWidgetsInkCannotCarryAtAA_IsNotUsed()
    {
        _tenant.SetAccent("#6a6a6a");

        var view = await Build().GetAsync(Slug, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal(WidgetColour.Default.Hex, view.ColourHex);
    }

    [Fact]
    public async Task OnlyClassesAVisitorCouldBookNow_AreListed_InStartOrder()
    {
        _slots =
        [
            Slot("later", 30),
            Slot("full", 5, booked: 10, capacity: 10),
            Slot("cancelled", 6, status: PublicClassStatus.Cancelled),
            Slot("already started", -0.5),
            Slot("sooner", 3, booked: 9, capacity: 10),
        ];

        var view = await Build().GetAsync(Slug, CancellationToken.None);

        Assert.Equal(["sooner", "later"], view!.Classes.Select(c => c.Title));
    }

    // #11449 — classes that start together keep one order between two reads of the page.
    [Fact]
    public async Task ClassesOfOneStart_AreListedByTheirId()
    {
        _slots = [.. new[] { Slot("a", 3), Slot("b", 3), Slot("c", 3), Slot("d", 3) }.OrderByDescending(s => s.Id)];

        var view = await Build().GetAsync(Slug, CancellationToken.None);

        Assert.Equal(_slots.Select(s => s.Id).Order(), view!.Classes.Select(c => c.SlotId));
    }

    [Fact]
    public async Task TheReadIsTheFourteenDayWindowFromNow()
    {
        await Build().GetAsync(Slug, CancellationToken.None);

        await _schedule.Received(1).GetPublicCalendarAsync(Slug, Now, Now.AddDays(14), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AClass_CarriesItsFactsAndAMediaPathForTheFace()
    {
        _slots = [Slot("Online yin", 4, booked: 2, capacity: 12, format: "Online")];

        var c = Assert.Single((await Build().GetAsync(Slug, CancellationToken.None))!.Classes);

        Assert.Equal(("Online yin", 12, 2, 35000L, "Olena", "/media/avatars/olena.webp", "yoga", true, false),
            (c.Title, c.Capacity, c.Booked, c.PriceKopecks!.Value, c.TeacherName, c.TeacherAvatarUrl, c.Discipline, c.Online, c.Individual));
    }
}
