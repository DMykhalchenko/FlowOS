using FlowOS.Web.Components.Shared;
using FlowOS.BuildingBlocks.Domain.Online;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// T1a / #2004 — the event-detail renders the slot view + capacity + person-focus hero; the state-based
// primary lives on the contextual nav-dock (ShellDockState), not an in-page button row.
// #2524 — the dock's labels are LOCALIZED now, so under the invariant/EN test culture they render in
// English. They used to be hardcoded Ukrainian literals — eleven «Закрити» across the detail family, plus
// «Записатися» · «Скасувати» · «Провести заняття» · «Стати в чергу» · «Підтвердити» · «Назад» on EventDetail's
// own dock — and each one's comment justified itself by pointing at the previous one. It stayed invisible
// while every key beside it happened to be Ukrainian too, and became plainly visible the moment a localized
// «Follow»/«Invite» landed next to it (#2519/#2543): one dock, two languages.
public sealed partial class EventDetailPageTests : FlowOSTestContext
{
    // #5178 — the pay key names the VERB only; the amount lives in the body's price row. Held in one
    // constant because two of the five assertions below are DoesNotContain: a label changed in the
    // component and not here would make those pass trivially — the key could be offered and the negative
    // assertion would still be true, which is precisely the money guard #3637 exists to hold.
    private const string PayKeyLabel = "Pay";

    // A class that has ALREADY BEGUN. Most tests here want this: the conduct key («Провести заняття»)
    // appears only from StartUtc onwards, so the whole Conduct_* group depends on it being past —
    // `Conduct_KeyIsAbsent_BeforeTheClassBegins` even declares its own local `future` to say so.
    private static readonly DateTimeOffset Start = new(2025, 6, 1, 8, 0, 0, TimeSpan.Zero);

    // #3067 — a class that has NOT begun, for the tests about the BOOKING keys.
    //
    // One constant used to serve both states, which is how five booking-key tests came to assert that
    // «Записатися» appears on a class from June 2025. They passed because nothing withheld the key on a
    // past class — the fixture encoded the defect it should have caught. Relative, so it cannot silently
    // drift into the past the way a fixed date does. No test asserts on the rendered date.
    private static readonly DateTimeOffset Upcoming = DateTimeOffset.UtcNow.AddDays(7);
    private bool _myBookingMovedLate;

    // A class that has long begun: the booked sheet's head and facts (#8301) are for a class ahead, so the student's own row is still drawn here.
    private static readonly DateTimeOffset StartedClass = new(2020, 1, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeAttendanceAdminClient _attendanceClient = new();
    private FakeEventDetailClient? _fake;

    // #14173 — the add key of the conduct sheet moves the page to the doors it opens.
    private Bunit.JSRuntimeInvocationHandler? _reveal;
    private FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode? _hybridMyMode;
    private bool _myBookingByActor;

    private FlowOS.Modules.Attendance.Application.Queries.StudentMark _myMark;
    private FlowOS.Web.Booking.CouponOffer? _coupon;

    private void UseClient(
        EventDetailViewModel? model, Guid? myBooking = null, bool hasMembership = false, bool trialEligible = false,
        bool myBookingIsTrial = false, bool hasCalendarConflict = false, bool trialIsDiscounted = false,
        long? trialDiscountedPriceKopecks = null, BookingPaymentState? paymentState = null,
        bool membershipNotCovering = false, FlowOS.Web.Booking.OnlineJoinResult? onlineJoin = null,
        FlowOS.Web.Booking.OnlineRoomView? onlineRoom = null, FlowOS.Web.Booking.StudentQueuedEntryDto? myQueueEntry = null, bool leaveQueueThrows = false, FlowOS.Web.Booking.StudentSeatOfferDto? myOffer = null, LeaderReplacedOffer? leaderOffer = null)
    {
        _reveal = JSInterop.SetupModule($"./js/reveal.js?v={FlowOS.Web.AssetVersion.Current}").SetupVoid("reveal", _ => true).SetVoidResult();
        Services.AddScoped<IEventDetailClient>(_ => _fake = new FakeEventDetailClient(model, myBooking, hasMembership, trialEligible, myBookingIsTrial, hasCalendarConflict, trialIsDiscounted)
        {
            LeaderOffer = leaderOffer,
            MyMark = _myMark,
            Coupon = _coupon,
            BookingMovedLate = () => _myBookingMovedLate,
            MyQueueEntry = myQueueEntry,
            MyOffer = myOffer,
            LeaveQueueThrows = leaveQueueThrows,
            TrialDiscountedPriceKopecks = trialDiscountedPriceKopecks,
            PaymentState = paymentState,
            HoldsNonCoveringMembership = membershipNotCovering,
            OnlineJoin = onlineJoin ?? FlowOS.Web.Booking.OnlineJoinResult.NotAvailable,
            OnlineRoom = onlineRoom,
            MyMode = _hybridMyMode,
            // Read when the page resolves the client, so a test may set the field after UseClient.
            BookingByActor = () => _myBookingByActor,
        });
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());
        // #6365 — EventDetail now unconditionally @injects ICrmAdminClient for the visitor door; every
        // render needs a registration, not only the pre-existing pre-class add-participant tests.
        Services.AddScoped<FlowOS.Web.CRM.ICrmAdminClient>(_ => new FakeCrmAdminClient());
    }

    // #3172 — a plain student viewer (a linked actor, no host/tenant), so the Book key appears and the
    // booking step's membership-gated option depends only on whether they hold a membership.
    private static ClaimsPrincipal StudentUser(Guid actorId) => new(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, actorId.ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Student),
        ], "test"));

    private static ClaimsPrincipal HostUser(Guid actorId, Guid tenantId) => new(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, actorId.ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString()),
        ], "test"));

    [Fact]
    public void Free_NamesTheClass_AndOffersTheBookKeyOnTheDock()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        // The class sheet of the board names the class (the old person-focus hero and the dots meter went with their release flag, #10947).
        Assert.Contains("Ранкова Hatha", cut.Markup);
        // «Записатися» is a contextual-dock key, not page markup.
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Book");
    }

    // ── #7353 layer 2 (board TakeSeat) — «Взяти місце» ────────────────────────────────────────────
    private static FlowOS.Web.Booking.StudentSeatOfferDto AnOffer(Guid slotId, Guid tenantId) =>
        new(Guid.NewGuid(), tenantId, slotId, Upcoming.AddHours(-20));

    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, Guid Offer) RenderOffered(
        long? price = 35_000, bool registerFails = false, bool classStarted = false, bool hasMembership = false,
        bool trialEligible = false, bool trialDiscounted = false, long? trialPrice = null, int? hybridHallBooked = null)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var offer = AnOffer(id, tenantId);
        var start = classStarted ? new DateTimeOffset(2020, 1, 1, 10, 0, 0, TimeSpan.Zero) : Upcoming;
        var model = new EventDetailViewModel(id, "Mat Pilates", start, start.AddHours(1), "My Studio", tenantId, "Катерина", null, 8, 4, "BookingOpen", null, price);
        UseClient(hybridHallBooked is { } hall ? model with { Format = "Hybrid", Booked = 8, HallBooked = hall } : model,
            hasMembership: hasMembership, myOffer: offer, trialEligible: trialEligible, trialIsDiscounted: trialDiscounted,
            trialDiscountedPriceKopecks: trialPrice);
        // The client is resolved when the page renders, so what the booking will answer is set after it.
        var cut = RenderAs(id, StudentUser(Guid.NewGuid()));
        if (registerFails)
            _fake!.RegisterResult = RegisterOutcome.Failed;
        else
            _fake!.BookingIdAfterRegister = Guid.NewGuid();
        return (cut, offer.EntryId);
    }

    [Fact]
    public void AnOfferedSeat_OpensAsTheShortSheet_WithTheHoldAsOneGreenRow_AndTheThreeKeys()
    {
        var (cut, _) = RenderOffered();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shs")));
        Assert.Equal("Mat Pilates", cut.Find(".shs-title").TextContent.Trim());
        Assert.Equal("Катерина", cut.Find(".shs-who").TextContent.Trim());
        var held = cut.FindAll(".shs-row").First(r => r.TextContent.Contains("holding the seat"));
        Assert.Contains("shs-value--paid", held.InnerHtml);
        Assert.StartsWith("until", held.QuerySelector(".shs-value")!.TextContent.Trim());
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Equal(["Back", "Decline", "Take the seat"], dock.AllKeys().Select(k => k.Label).ToArray()));
        Assert.Equal(DockKeyKind.Default, dock.AllKeys().Single(k => k.Label == "Decline").Kind);
        Assert.Equal(DockKeyKind.Primary, dock.AllKeys().Single(k => k.Label == "Take the seat").Kind);
    }

    // #14109 — the offered seat of a hybrid class is a hall seat: taken again by somebody else, there is nothing to take, and the class is booked online instead.
    [Theory]
    [InlineData(7, true)]
    [InlineData(8, false)]
    public void AnOfferedSeatOfAHybridClass_IsOfferedOnlyWhileTheHallHasIt(int hallBooked, bool offered)
    {
        var (cut, _) = RenderOffered(hybridHallBooked: hallBooked);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.NotEmpty(dock.AllKeys()));
        cut.WaitForAssertion(() => Assert.Equal(offered, dock.AllKeys().Any(k => k.Label == "Take the seat")));
        if (!offered)
            cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Kind == DockKeyKind.Primary));
    }

    [Fact]
    public async Task TakingTheSeat_BooksTheClass_AndThenAnswersTheOffer()
    {
        var (cut, entry) = RenderOffered();
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Take the seat"));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Take the seat").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal([entry], _fake!.AcceptedOffers));
        Assert.True(_fake!.Registered);
        Assert.Empty(cut.FindAll(".shs-title"));
    }

    // #13771 — booked in the sheet, the booked view asks what to keep.
    [Fact]
    public async Task ABookingMadeInTheSheet_IsFollowedByTheQuestion()
    {
        Services.AddSingleton(AfterBookingQuestionTests.AsksAboutTheTeacher());
        var (cut, _) = RenderOffered();
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Take the seat"));
        Assert.Empty(cut.FindAll("[data-block=after-booking]"));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Take the seat").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-block=after-booking]")));
    }

    [Fact]
    public async Task TakingTheSeat_WhenTheBookingIsRefused_LeavesTheOfferUnanswered()
    {
        var (cut, _) = RenderOffered(registerFails: true);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Take the seat"));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Take the seat").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(_fake!.Registered));
        Assert.Empty(_fake!.AcceptedOffers);
    }

    [Fact]
    public async Task Declining_AnswersTheOffer_AndLeavesTheSheet()
    {
        var (cut, entry) = RenderOffered();
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Decline"));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Decline").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal([entry], _fake!.DeclinedOffers));
        Assert.Empty(cut.FindAll(".shs-title"));
        Assert.False(_fake!.Registered);
    }

    [Fact]
    public async Task Back_LeavesTheSheetForTheClass_AndAReloadDoesNotOpenItAgain()
    {
        var (cut, _) = RenderOffered();
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Take the seat"));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Back").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Book"));
        Assert.Empty(cut.FindAll(".shs-title"));
        Assert.Empty(_fake!.DeclinedOffers);
        Assert.Empty(_fake.AcceptedOffers);
    }

    [Fact]
    public void WithNoOffer_TheClassOpensAsBefore()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Mat Pilates", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Катерина", null, 8, 4, "BookingOpen", null, 35_000));

        var cut = RenderAs(id, StudentUser(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Contains(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.Label == "Book"));
        Assert.Empty(cut.FindAll(".shs-title"));
    }

    [Fact]
    public void ABookedClass_SaysWhatItLeavesOnTheMembership()
    {
        var id = Guid.NewGuid();
        var booking = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var memberships = NSubstitute.Substitute.For<FlowOS.Web.Memberships.IStudentMembershipsClient>();
        NSubstitute.SubstituteExtensions.ReturnsForAnyArgs(
            memberships.GetBookedAsync(default, default, default, default, default),
            Task.FromResult<FlowOS.Web.Memberships.BookedMembershipView?>(new(4, 8, new DateTimeOffset(2099, 12, 12, 0, 0, 0, TimeSpan.Zero))));
        Services.AddSingleton(memberships);
        UseClient(new EventDetailViewModel(id, "Mat Pilates", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Катерина", null, 8, 4, "BookingOpen", null, 35_000), myBooking: booking);

        var cut = RenderAs(id, StudentUser(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Equal("4 of 8 left after this · until 12 Dec", cut.Find("[data-testid=esv-membership]").TextContent.Trim()));
        NSubstitute.SubstituteExtensions.Received(memberships, 1).GetBookedAsync(NSubstitute.Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), booking, tenantId, Upcoming, NSubstitute.Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AnOfferForAClassThatHasBegun_IsNotShown()
    {
        var (cut, _) = RenderOffered(classStarted: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".esv-title")));
        Assert.Empty(cut.FindAll(".shs-title"));
    }

    [Fact]
    public async Task ThePayRow_OpensTheListOfWays_AndAPickComesBackToTheSheet()
    {
        var (cut, _) = RenderOffered();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shs-row--choice")));

        cut.Find(".shs-row--choice").Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pw-way").Count));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Equal(["Back"], dock.AllKeys().Select(k => k.Label).ToArray());

        cut.FindAll(".pw-way")[1].Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".pw-way")));
        Assert.NotEmpty(cut.FindAll(".shs-title"));
        await cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().AllKeys().Single(k => k.Label == "Take the seat").OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.True(_fake!.Registered));
        Assert.Equal(BookingPayTiming.PayAfter, _fake!.RegisteredTiming);
    }

    // #12055 — a newcomer whose first class here is discounted takes the seat at that figure (the dock asks for the trial and the
    // order is written at it), so the ways to pay name it, not the class price.
    [Fact]
    public void TheWaysToPay_OfANewcomerWithADiscountedFirstClass_NameTheFirstClassPrice()
    {
        var (cut, _) = RenderOffered(price: 50_000, trialEligible: true, trialDiscounted: true, trialPrice: 30_000);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shs-row--choice")));

        cut.Find(".shs-row--choice").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pw-way")));
        foreach (var way in cut.FindAll(".pw-way"))
        {
            var text = way.TextContent.Replace("\u00A0", " ");
            Assert.Contains("300", text);
            Assert.DoesNotContain("500", text);
        }
    }

    [Fact]
    public void WithOnlyOneWayToPay_TheRowIsAFact_NotAChoice()
    {
        var (cut, _) = RenderOffered(hasMembership: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shs-title")));
        Assert.Contains(cut.FindAll(".shs-row"), r => r.TextContent.Contains("Payment"));
        Assert.Empty(cut.FindAll(".shs-row--choice"));
    }

    [Fact]
    public void AFreeClass_HasNoPayRow()
    {
        var (cut, _) = RenderOffered(price: null);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shs-title")));
        Assert.Empty(cut.FindAll(".shs-row--choice"));
    }

    // ── #2523 — you cannot attend the thing you are RUNNING ───────────────────────────────────────
    // The dock used to offer «Записатися» to ANY viewer of a non-full slot, including the studio host of
    // its tenant and the instructor teaching it: a practitioner could take a seat in their own class, which
    // is nonsense as a commitment and corrupts the class's capacity and attendance.

    [Fact]
    public void TheHostOfTheClassesStudio_GetsNoBookingKey()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Book");
        // …and not the waitlist either: queueing for your own class is the same nonsense one step removed.
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Join the waitlist");
    }

    [Fact]
    public void TheInstructorTeachingTheClass_GetsNoBookingKey()
    {
        var id = Guid.NewGuid();
        var instructorActorId = Guid.NewGuid();
        // NOT a host — just the teacher who is running this class.
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", instructorActorId, 8, 4, "BookingOpen", null, null));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, instructorActorId.ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Book");
    }

    [Fact]
    public void TheInstructorTeachingTheClass_NoCalendarConflict_SeesNoWarnLine()
    {
        var id = Guid.NewGuid();
        var instructorActorId = Guid.NewGuid();
        UseClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", instructorActorId, 8, 4, "BookingOpen", null, null),
            hasCalendarConflict: false);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, instructorActorId.ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain("ev-banner--warn", cut.Markup);
    }

    // A DIFFERENT viewer (not the instructor) must never see the conflict line even when the fake client
    // is primed to answer true — HasCalendarConflictAsync is only ever CALLED for the teaching instructor
    // (LoadAsync's own gate), so a client that always answered true would still render nothing here.
    [Fact]
    public void AStudentViewer_NeverSeesTheInstructorsCalendarConflictLine()
    {
        var id = Guid.NewGuid();
        UseClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", Guid.NewGuid(), 8, 4, "BookingOpen", null, null),
            hasCalendarConflict: true);

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain("ev-banner--warn", cut.Markup);
    }

    // The gate is OWNERSHIP, not "is a practitioner": a teacher attending someone ELSE's class is a student
    // of that class, and must still be able to book it.
    [Fact]
    public void APractitionerViewingSomeoneElsesClass_StillGetsTheBookingKey()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", Guid.NewGuid(), 8, 4, "BookingOpen", null, null));

        // A Host — but of a DIFFERENT tenant than the class's.
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Book");
    }

    // ── #3353 — «Редагувати» lives on the contextual nav-dock now, beside «Назад», not in the hero. The
    // hero ctx keeps only the studio-follow, and it stays hidden for the owner (following your own studio
    // is nonsense, the same shape as booking your own class, #2939).
    [Fact]
    public void HostOfThisTenant_SeesEditKeyOnDock_AndNoHeroFollow()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        // A FUTURE class — the edit affordance is gated on StartUtc > UtcNow (#3297).
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        // The owner edits — a dock key beside «Назад»…
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Edit");
        // …and is never offered «follow your own studio»: the header carries no follow button at all.
        Assert.Empty(cut.FindAll(".ev-hero button"));
    }

    // ── #3297 — «Редагувати» is withheld once the class has begun: the domain refuses editing a started
    // slot (ScheduleSlot.UpdateTimeRange/UpdateDetails → schedule.slot_already_started), so the affordance
    // must not offer an action the aggregate rejects. A host of a BEGUN class gets neither the edit dock
    // key (domain-refused) nor the studio-follow (own studio is nonsense).
    [Fact]
    public void HostOfThisTenant_OnBegunClass_SeesNeitherEditKeyNorStudioFollow()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        // Start is 2025-06-01 — well in the past, i.e. the class has begun.
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        // Wait for the loaded hero (the studio name is present once resolved), then assert the affordance
        // is gone rather than racing an as-yet-unresolved dock.
        cut.WaitForAssertion(() => Assert.Contains("My Studio", cut.Find(".eov-eyebrow").TextContent));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        // No edit key — the domain refuses editing a started slot.
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Edit");
        // …and no studio-follow either: _canEdit stays the outer ownership gate, so a host never falls
        // through to «follow your own studio».
        Assert.Empty(cut.FindAll("button.ev-hero-act"));
    }

    [Fact]
    public void NonOwnerSignedIn_SeesNoFollowControl_AndNoEditKeyOnDock()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", Guid.NewGuid(), 8, 4, "BookingOpen", null, null, EventType: "Individual"));

        // A signed-in person who neither hosts this tenant nor teaches this class.
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        // Revision 3 — «Стежити» moved to /p/{slug} and /s/{slug}: the header is identity only, for everyone.
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Empty(cut.FindAll(".esv-head button"));
        Assert.DoesNotContain("Follow", cut.Find(".esv").TextContent);
        // …and never sees the host edit key.
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Edit");
    }

    // ── #6608 — «Дублювати»: ownership only, NOT time-gated. The whole point is copying a class that has
    // already happened, and «Редагувати» is withheld for exactly that case — so this pair (edit gone,
    // clone still there) is what would fail if the key were ever tied to the edit gate again.
    [Fact]
    public void HostOfThisTenant_OnBegunClass_SeesCloneKey_ButNotEdit()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Duplicate"));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Edit");
    }

    [Fact]
    public void HostOfThisTenant_OnFutureClass_SeesEditAndCancel_AndNoCloneKey_TheCloneIsInsideEdit()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Edit"));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Cancel");
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Duplicate");
    }

    // Owner, 2026-10-21 21:39 (staging): «EventDetail по-прежнему отдаёт 5 ключей». The dock holds at most three keys, held by the CODE — and this is the test that proves the guard reaches EventDetail: the host's
    // future class is the state with the most keys (Назад · Редагувати · Додати запис · Написати записаним · Дублювати), and it is rendered WITHOUT any exemption.
    [Fact]
    public void HostOfThisTenant_OnFutureClass_DockHoldsThreeKeysAtMost()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        Assert.True(dock.Current!.KeyCount <= 3, "The host's dock has " + dock.Current.KeyCount + " keys: " + string.Join(" · ", dock.Current.Keys!.Select(k => k.Label)));
    }

    // #10828 (boards EventOwnerStarted, SlotPause, SlotPaused; owner D52-E14) — SlotDetail folds into this sheet: a class that is running has «Розсилка · Пауза · Відмітити» on the dock, a paused one «Відновити» where «Пауза» was,
    // and a held or paused class says so in the owner view's eyebrow and band (EventOwnerViewTests).
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderHostOf(Guid id, Guid tenantId, string status, DateTimeOffset? resumeAt = null)
    {
        JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}").SetupVoid("bringIntoView", _ => true).SetVoidResult();
        // Running: long begun and not over (the two constants of this file).
        UseClient(new EventDetailViewModel(id, "Мобільність", StartedClass, Upcoming, "My Studio", tenantId, "Олена", null, 8, 4, status, null, null, ResumeAtUtc: resumeAt));

        ActivateHostFacet();
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
    }

    [Fact]
    public void HostOfARunningClass_DockOffersPause_AndNotResume()
    {
        var cut = RenderHostOf(Guid.NewGuid(), Guid.NewGuid(), "BookingOpen");

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        var labels = dock.Current!.Keys!.Select(k => k.Label).ToList();
        Assert.Contains("Pause", labels);
        Assert.DoesNotContain("Resume", labels);
        Assert.True(dock.Current.KeyCount <= 3, string.Join(" · ", labels));
    }

    [Fact]
    public void HostOfAPausedClass_DockOffersResumeInPlaceOfPause()
    {
        var cut = RenderHostOf(Guid.NewGuid(), Guid.NewGuid(), "Paused", Upcoming);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        var labels = dock.Current!.Keys!.Select(k => k.Label).ToList();
        Assert.Contains("Resume", labels);
        Assert.DoesNotContain("Pause", labels);
    }

    // The step and its calls (SlotDetail's pause tests, moved with the step — #10828). The fake is the context's own substitute; what it was asked is the assertion, never a key's label alone.
    private IScheduleAdminClient? _scheduleAdmin;

    // Registered at the first call — before anything renders, as the container requires; the context's own substitute is shadowed (the last registration wins).
    private IScheduleAdminClient ScheduleAdminFake()
    {
        if (_scheduleAdmin is null)
        {
            _scheduleAdmin = Substitute.For<IScheduleAdminClient>();
            Services.AddSingleton(_scheduleAdmin);
        }

        return _scheduleAdmin;
    }

    private IEnumerable<string> DockLabels() => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Select(k => k.Label);

    private DockKey DockKeyOf(string label) => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Label == label);

    private async Task<IRenderedComponent<CascadingValue<Task<AuthenticationState>>>> OpenThePauseStepAsync(Guid id, Guid tenantId, int booked = 6)
    {
        var api = ScheduleAdminFake();
        api.GetAvailabilityAsync(Arg.Any<TenantId>(), id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ClassAvailabilityDto?>(new ClassAvailabilityDto(id, StartedClass, Upcoming, 8, booked, true, true)));
        var cut = RenderHostOf(id, tenantId, "BookingOpen");
        cut.WaitForAssertion(() => Assert.Contains("Pause", DockLabels()));
        await cut.InvokeAsync(DockKeyOf("Pause").OnClick.InvokeAsync);
        cut.WaitForAssertion(() => Assert.Contains("Pause the class", DockLabels()));
        return cut;
    }

    private static string ChipTime(AngleSharp.Dom.IElement chip) => chip.TextContent.Replace("✓ ", "");

    [Fact]
    public async Task ThePauseKey_OnlyOpensTheStep_ItsDockIsBackAndPauseTheClass_AndNothingIsPausedYet()
    {
        var id = Guid.NewGuid();
        var cut = await OpenThePauseStepAsync(id, Guid.NewGuid());

        Assert.Equal(["Back", "Pause the class"], DockLabels());
        Assert.NotEmpty(cut.FindAll(".ev-pause"));
        await ScheduleAdminFake().DidNotReceiveWithAnyArgs().PauseSlotAsync(default, default, default, default);
    }

    [Fact]
    public async Task ThePauseStep_OffersFourTenMinuteChips_TheSecondIsChecked_AndNoReasonIsAsked()
    {
        var cut = await OpenThePauseStepAsync(Guid.NewGuid(), Guid.NewGuid());

        var chips = cut.FindAll("button.ev-chip");
        Assert.Equal(4, chips.Count);
        Assert.Equal(["false", "true", "false", "false"], chips.Select(c => c.GetAttribute("aria-checked")));
        var minutes = chips.Select(c => TimeSpan.ParseExact(ChipTime(c), @"hh\:mm", null).TotalMinutes).ToList();
        Assert.All(minutes, m => Assert.Equal(0, m % 10));
        Assert.Empty(cut.FindAll(".ev-pause input[type=text]"));
    }

    [Fact]
    public async Task Pausing_SendsTheCheckedChipsMoment_AnnouncesIt_AndTheDetailReloads()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var cut = await OpenThePauseStepAsync(id, tenantId);
        var promised = ChipTime(cut.FindAll("button.ev-chip")[1]);
        var studio = Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>();
        ScheduleAdminFake().PauseSlotAsync(Arg.Any<TenantId>(), id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ScheduleSlotDto(id, "Мобільність", StartedClass, Upcoming, 8, "Paused")));

        await cut.InvokeAsync(DockKeyOf("Pause the class").OnClick.InvokeAsync);

        await ScheduleAdminFake().Received(1).PauseSlotAsync(
            Arg.Is<TenantId>(t => t.Value == tenantId), id, Arg.Is<DateTimeOffset>(at => studio.ToDisplay(at).ToString("HH:mm", null) == promised), Arg.Any<CancellationToken>());
        Assert.Equal("Class paused", Services.GetRequiredService<ShellNotices>().Announcement);
    }

    [Fact]
    public async Task ChoosingAnotherChip_ChangesWhatIsPromised()
    {
        var id = Guid.NewGuid();
        var cut = await OpenThePauseStepAsync(id, Guid.NewGuid());
        var lastTime = ChipTime(cut.FindAll("button.ev-chip")[3]);
        var studio = Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>();

        await cut.InvokeAsync(() => cut.FindAll("button.ev-chip")[3].Click());
        cut.WaitForAssertion(() => Assert.Equal("✓ " + lastTime, cut.FindAll("button.ev-chip")[3].TextContent));
        await cut.InvokeAsync(DockKeyOf("Pause the class").OnClick.InvokeAsync);

        await ScheduleAdminFake().Received(1).PauseSlotAsync(
            Arg.Any<TenantId>(), id, Arg.Is<DateTimeOffset>(at => studio.ToDisplay(at).ToString("HH:mm", null) == lastTime), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ThePauseStepPreview_ReadsTheWayTheScheduleWill_WithTheBookedCount()
    {
        var cut = await OpenThePauseStepAsync(Guid.NewGuid(), Guid.NewGuid(), booked: 6);

        cut.WaitForAssertion(() => Assert.Contains("6 booked", cut.Find(".ev-pause-row").TextContent));
        var row = cut.Find(".ev-pause-row").TextContent;
        Assert.Contains("Мобільність", row);
        Assert.Contains("Pause · we will continue at " + ChipTime(cut.FindAll("button.ev-chip")[1]), row);
    }

    [Fact]
    public async Task Back_LeavesThePauseStep_AndPausesNothing()
    {
        var cut = await OpenThePauseStepAsync(Guid.NewGuid(), Guid.NewGuid());

        await cut.InvokeAsync(DockKeyOf("Back").OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.Contains("Pause", DockLabels()));
        Assert.Empty(cut.FindAll(".ev-pause"));
        await ScheduleAdminFake().DidNotReceiveWithAnyArgs().PauseSlotAsync(default, default, default, default);
    }

    [Fact]
    public async Task APauseRefusal_StaysOnThePauseStep_SaysSo_AndAnnouncesNothing()
    {
        var id = Guid.NewGuid();
        var cut = await OpenThePauseStepAsync(id, Guid.NewGuid());
        ScheduleAdminFake().PauseSlotAsync(Arg.Any<TenantId>(), id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns<Task<ScheduleSlotDto>>(_ => throw new InvalidOperationException("schedule.slot_already_ended"));

        await cut.InvokeAsync(DockKeyOf("Pause the class").OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-notice")));
        Assert.NotEmpty(cut.FindAll(".ev-pause"));
        Assert.Null(Services.GetRequiredService<ShellNotices>().Announcement);
    }

    [Fact]
    public async Task ResumeKey_CallsTheClient_AndAnnouncesIt()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        ScheduleAdminFake().ResumeSlotAsync(Arg.Any<TenantId>(), id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ScheduleSlotDto(id, "Мобільність", StartedClass, Upcoming, 8, "BookingOpen")));
        var cut = RenderHostOf(id, tenantId, "Paused", Upcoming);
        cut.WaitForAssertion(() => Assert.Contains("Resume", DockLabels()));

        await cut.InvokeAsync(DockKeyOf("Resume").OnClick.InvokeAsync);

        await ScheduleAdminFake().Received(1).ResumeSlotAsync(Arg.Is<TenantId>(t => t.Value == tenantId), id, Arg.Any<CancellationToken>());
        Assert.Equal("Class resumed", Services.GetRequiredService<ShellNotices>().Announcement);
    }

    // #8762 (D15-W4, board Swipe) — the swipe key «Продовжити» of «Розклад» opens the class sheet and runs the dock key's own action.
    [Fact]
    public void TheResumeIntent_OnAPausedClass_ResumesIt()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        ScheduleAdminFake().ResumeSlotAsync(Arg.Any<TenantId>(), id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ScheduleSlotDto(id, "Мобільність", StartedClass, Upcoming, 8, "BookingOpen")));
        UseClient(new EventDetailViewModel(id, "Мобільність", StartedClass, Upcoming, "My Studio", tenantId, "Олена", null, 8, 4, "Paused", null, null, ResumeAtUtc: Upcoming));
        ActivateHostFacet();

        Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true).Add(p => p.Intent, EventDetailIntent.Resume)));

        ScheduleAdminFake().Received(1).ResumeSlotAsync(Arg.Any<TenantId>(), id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void HostOfAClassHeldByAnAlarm_HasNeitherPauseNorResume()
    {
        var cut = RenderHostOf(Guid.NewGuid(), Guid.NewGuid(), "Alarm");

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        var labels = dock.Current!.Keys!.Select(k => k.Label).ToList();
        Assert.DoesNotContain("Pause", labels);
        Assert.DoesNotContain("Resume", labels);
    }

    // #8371 — a host booked on a class of her own space that someone else leads: Message · Edit · Cancel (the class) · Cancel booking is four keys, and ShellDockState refuses a fourth
    // (dock.too_many_keys), so the detail did not open at all. The board draws no fourth key; the viewer's own booking is the one she can lose here, so it keeps its place and the class's
    // «Скасувати» yields (it stays reachable from «Змінити»).
    [Fact]
    public void HostBookedOnAClassOfHerOwnSpace_DockHoldsThreeKeysAtMost()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null), myBooking: Guid.NewGuid());

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        var labels = dock.Current!.Keys!.Select(k => k.Label).ToList();
        Assert.True(dock.Current.KeyCount <= 3, "The host's dock has " + dock.Current.KeyCount + " keys: " + string.Join(" · ", labels));
        // Her own booking is cancelled from the owner view's body (CanCancelOwn), not from a dock key.
        Assert.Contains("Edit", labels);
    }

    // ── #8251 (EventOwner / EventTeacher) — the host's «Скасувати»: the dock key only OPENS a step of this sheet (D41-F6a), the reason is its required step, and the destructive key is the step's.
    private IReadOnlyList<DockKey> DockKeys => Services.GetRequiredService<ShellDockState>().Current?.Keys ?? [];

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderHostOfAClassAhead(Guid id, Guid tenantId)
    {
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        ActivateHostFacet();
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
    }

    private async Task OpenTheCancelStepAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Role == DockRoles.ConfirmOpener));
        await cut.InvokeAsync(DockKeys.Single(k => k.Role == DockRoles.ConfirmOpener).OnClick.InvokeAsync);
        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Role == DockRoles.Confirm));
    }

    // #8762 (D15-W4, boards Swipe) — the host's swipe key «Скасувати» opens the sheet INTO the cancel-class step (the confirmation) and cancels nothing by itself.
    [Fact]
    public void CancelClassIntent_OnTheHostsClassAhead_OpensTheConfirmStep_AndCancelsNothing()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        ActivateHostFacet();

        Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true).Add(p => p.Intent, EventDetailIntent.CancelClass)));

        Assert.Equal(1, DockKeys.Count(k => k.Role == DockRoles.Confirm));
        Assert.Empty(_fake!.CancelledClasses);
    }

    // #8762 layer 10 (D15-W4) — the host's swipe key «Записати учня» opens the sheet INTO the add-participant step of the dock's «Додати запис»: its three doors are drawn, nobody is added.
    [Fact]
    public void AddStudentIntent_OnTheHostsClassAhead_OpensTheAddParticipantStep_AndAddsNobody()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        ActivateHostFacet();

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true).Add(p => p.Intent, EventDetailIntent.AddStudent)));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("button.ev-phone-line").Count));
    }

    [Fact]
    public void NoIntent_OnTheHostsClassAhead_OpensNoStep()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        ActivateHostFacet();

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Role == DockRoles.ConfirmOpener));
        Assert.DoesNotContain(DockKeys, k => k.Role == DockRoles.Confirm);
    }

    [Fact]
    public async Task HostsCancelKey_IsRose_OnlyOpensTheStep_AndCancelsNothing()
    {
        var id = Guid.NewGuid();
        var cut = RenderHostOfAClassAhead(id, Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Role == DockRoles.ConfirmOpener));
        Assert.Equal(DockKeyKind.Destructive, DockKeys.Single(k => k.Role == DockRoles.ConfirmOpener).Kind);

        await OpenTheCancelStepAsync(cut);

        Assert.Empty(_fake!.CancelledClasses);
    }

    [Fact]
    public async Task HostsCancelStep_AsksTheQuestion_AndTheDockIsBackAndTheDestructiveKey_UntilAReasonIsWritten()
    {
        var cut = RenderHostOfAClassAhead(Guid.NewGuid(), Guid.NewGuid());

        await OpenTheCancelStepAsync(cut);

        Assert.Contains("Cancel this class?", cut.Markup);
        Assert.Equal([DockRoles.Back, DockRoles.Confirm], DockKeys.Select(k => k.Role));
        Assert.Equal(DockKeyKind.Danger, DockKeys[1].Kind);
        Assert.False(DockKeys[1].Enabled);
        Assert.NotEmpty(cut.FindAll(".fcs-hint"));

        await cut.InvokeAsync(() => cut.Find("input.ev-reason").Input("Teacher is ill"));

        cut.WaitForAssertion(() => Assert.True(DockKeys[1].Enabled));
        Assert.Empty(_fake!.CancelledClasses);
    }

    [Fact]
    public async Task ConfirmingTheHostsCancel_SendsTheReasonUnderTheTenant_ClosesTheStep_AndTheDockHasNoCancelLeft()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var cut = RenderHostOfAClassAhead(id, tenantId);
        await OpenTheCancelStepAsync(cut);
        await cut.InvokeAsync(() => cut.Find("input.ev-reason").Input("Teacher is ill"));
        cut.WaitForAssertion(() => Assert.True(DockKeys[1].Enabled));

        await cut.InvokeAsync(DockKeys[1].OnClick.InvokeAsync);

        var call = Assert.Single(_fake!.CancelledClasses);
        Assert.Equal((new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(tenantId), id, "Teacher is ill"), call);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fcs")));
        cut.WaitForAssertion(() => Assert.DoesNotContain(DockKeys, k => k.Role is DockRoles.ConfirmOpener or DockRoles.Confirm));
    }

    // #10302 (ConfirmCancelPaid, DEC-405) — a class with paid bookings: the step draws a row per paid booking with the three outcomes, and sends the host's choice with the cancellation.
    [Fact]
    public async Task ConfirmingTheCancelOfAClassWithPaidBookings_SendsTheChosenOutcomePerBooking_AndNoChoiceIsLeftOut()
    {
        var chosen = Guid.NewGuid();
        var untouched = Guid.NewGuid();
        var cut = RenderHostOfAClassAhead(Guid.NewGuid(), Guid.NewGuid());
        _fake!.PaidBookings.Add(new FlowOS.Web.Scheduling.PaidBookingForCancel(chosen, "Марія Бондар", 45000, true));
        _fake.PaidBookings.Add(new FlowOS.Web.Scheduling.PaidBookingForCancel(untouched, "Ірина Шевченко", 45000, true));
        await OpenTheCancelStepAsync(cut);

        Assert.Equal(2, cut.FindAll("[data-testid=cancel-paid-row]").Count);
        var secondOfFirstRow = cut.FindAll("[data-testid=cancel-paid-row]")[0].QuerySelectorAll("button[role=radio]")[1];
        await cut.InvokeAsync(() => secondOfFirstRow.Click());
        await cut.InvokeAsync(() => cut.Find("input.ev-reason").Input("Teacher is ill"));
        cut.WaitForAssertion(() => Assert.True(DockKeys[1].Enabled));
        await cut.InvokeAsync(DockKeys[1].OnClick.InvokeAsync);

        Assert.Single(_fake.CancelledClasses);
        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.ClassCancelOutcome.OneClassMembership, _fake.SentOutcomes![chosen]);
        Assert.False(_fake.SentOutcomes.ContainsKey(untouched));
    }

    [Fact]
    public async Task APaidBookingWithNoClientInThePlace_OffersOnlyARefund()
    {
        var cut = RenderHostOfAClassAhead(Guid.NewGuid(), Guid.NewGuid());
        _fake!.PaidBookings.Add(new FlowOS.Web.Scheduling.PaidBookingForCancel(Guid.NewGuid(), string.Empty, 45000, false));
        await OpenTheCancelStepAsync(cut);

        Assert.Empty(cut.FindAll("[data-testid=cancel-paid-row] button[role=radio]"));
        Assert.Contains("Refund only", cut.Markup);
    }

    [Fact]
    public async Task AClassWithNoPaidBookings_KeepsTheOrdinaryCancelStep()
    {
        var cut = RenderHostOfAClassAhead(Guid.NewGuid(), Guid.NewGuid());
        await OpenTheCancelStepAsync(cut);

        Assert.Empty(cut.FindAll("[data-testid=cancel-paid-row]"));
    }

    [Fact]
    public async Task HostsCancelBack_ReturnsTheBodyAndTheSheetsOwnDock_WithoutCancellingAnything()
    {
        var cut = RenderHostOfAClassAhead(Guid.NewGuid(), Guid.NewGuid());
        await OpenTheCancelStepAsync(cut);

        await cut.InvokeAsync(DockKeys.Single(k => k.Role == DockRoles.Back).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Role == DockRoles.ConfirmOpener));
        Assert.DoesNotContain(DockKeys, k => k.Role == DockRoles.Confirm);
        Assert.Empty(_fake!.CancelledClasses);
    }

    [Fact]
    public async Task ARefusalOfTheHostsCancel_StaysOnTheStep_AndSaysSo()
    {
        var cut = RenderHostOfAClassAhead(Guid.NewGuid(), Guid.NewGuid());
        _fake!.CancelClassRefusal = "schedule.slot_already_started";
        await OpenTheCancelStepAsync(cut);
        await cut.InvokeAsync(() => cut.Find("input.ev-reason").Input("Teacher is ill"));
        cut.WaitForAssertion(() => Assert.True(DockKeys[1].Enabled));

        await cut.InvokeAsync(DockKeys[1].OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-notice")));
        Assert.Contains("Cancel this class?", cut.Markup);
        Assert.Empty(_fake.CancelledClasses);
    }

    [Theory]
    [InlineData(false, "BookingOpen")]   // the class has begun: ScheduleSlot.Cancel refuses it (schedule.slot_already_started)
    [InlineData(true, "Cancelled")]      // already cancelled: the domain would raise ClassCancelled a second time
    public void HostsCancel_IsNotOffered_OnAClassThatHasBegun_OrAlreadyBeenCancelled(bool ahead, string status)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var start = ahead ? Upcoming : Start;
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", start, start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, status, null, null));
        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        // The dock rendered keys (the positive half), so the absence below is not an empty dock.
        cut.WaitForAssertion(() => Assert.NotEmpty(DockKeys));
        Assert.DoesNotContain(DockKeys, k => k.Role == DockRoles.ConfirmOpener);
    }

    [Fact]
    public void HostsDock_BeforeTheStart_IsTheBoardsThreeKeys_InTheBoardsOrder_WithoutBack()
    {
        var cut = RenderHostOfAClassAhead(Guid.NewGuid(), Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Label == "Edit"));
        Assert.Equal(["Broadcast", "Edit", "Cancel"], DockKeys.Select(k => k.Label));
    }

    [Fact]
    public void HostsDock_OnABegunClass_IsWriteConductAndTheDuplicateWhereThereIsNoEdit()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Label == "Run the class"));
        Assert.Equal(["Broadcast", "Run the class", "Duplicate"], DockKeys.Select(k => k.Label));
    }

    // #9041 (EventOwnerCancelled) — the host's page of a class the host cancelled says «Cancelled» first, and the dock keeps the copy only: «Змінити», «Скасувати»
    // and «Розсилка» are what the domain refuses on it (EnsureNotCancelled, #7451).
    [Fact]
    public void HostOfACancelledClass_SeesTheCancelledEyebrow_AndTheDockIsTheDuplicateOnly()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 0, "Cancelled", null, null));
        UseNoRoster();
        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Label == "Duplicate"));
        Assert.Equal(["Duplicate"], DockKeys.Select(k => k.Label));
    }

    [Fact]
    public void HostOfALiveClass_SeesNoCancelledEyebrow()
    {
        var cut = RenderHostOfAClassAhead(Guid.NewGuid(), Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Label == "Edit"));
        Assert.Empty(cut.FindAll(".ev-cancelled-eyebrow"));
    }

    // ── #8251 (EventOwnerDraft) — a draft: «Чернетка · бачите лише ви», the dashed plate, and the dock «Змінити · Відкрити запис»; nothing to write to, no booking list, no «Скасувати».
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderHostOfADraft(Guid id, Guid tenantId)
    {
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 0, "Draft", null, null));
        UseNoRoster();
        ActivateHostFacet();
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
    }

    [Fact]
    public void HostOfADraft_SeesTheDraftEyebrowAndPlate_AndTheDockIsEditAndOpenBooking()
    {
        var cut = RenderHostOfADraft(Guid.NewGuid(), Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Label == "Open booking"));
        Assert.Equal(["Edit", "Open booking"], DockKeys.Select(k => k.Label));
        Assert.Equal(DockKeyKind.Primary, DockKeys.Last().Kind);
        // Nobody can book a draft: no booking list, no «+ Додати», nothing to write to.
        Assert.Empty(cut.FindAll("button.eov-add"));
        Assert.Empty(cut.FindAll(".ev-signup-heading"));
    }

    // #8762 (D15-W4, Swipe) — the swipe key «Відкрити запис» of a draft in «Розклад» opens the one class sheet and does what the dock key of the same name does; it was SlotDetail's job before D52-E14.
    [Fact]
    public void PublishIntent_OnTheHostsDraft_OpensItForBooking_UnderTheTenant()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 0, "Draft", null, null));
        UseNoRoster();
        ActivateHostFacet();

        Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true).Add(p => p.Intent, EventDetailIntent.Publish)));

        var opened = Assert.Single(_fake!.OpenedClasses);
        Assert.Equal((new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(tenantId), id), opened);
    }

    [Fact]
    public async Task OpenBooking_OpensTheDraftUnderTheTenant_AndTheDockBecomesTheOpenClassDock()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var cut = RenderHostOfADraft(id, tenantId);
        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Label == "Open booking"));

        await cut.InvokeAsync(DockKeys.Single(k => k.Label == "Open booking").OnClick.InvokeAsync);

        var opened = Assert.Single(_fake!.OpenedClasses);
        Assert.Equal((new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(tenantId), id), opened);
        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Label == "Cancel"));
        Assert.Equal(["Broadcast", "Edit", "Cancel"], DockKeys.Select(k => k.Label));
        Assert.Empty(cut.FindAll(".ev-draft-plate"));
        Assert.Empty(cut.FindAll(".ev-draft-eyebrow"));
    }

    [Fact]
    public void OwningPractitioner_OfAVenuelessDraft_SeesEditAndOpenBooking()
    {
        var id = Guid.NewGuid();
        var ownerActorId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(
            SlotId: id, Title: "Особисте заняття", StartUtc: Upcoming, EndUtc: Upcoming.AddHours(1),
            StudioName: string.Empty, TenantId: null, InstructorDisplayName: string.Empty, InstructorActorId: null,
            Capacity: 8, Booked: 0, Status: "Draft", HallName: null, PriceKopecks: null,
            OwnerActorId: ownerActorId));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(ownerActorId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Label == "Open booking"));
        Assert.Equal(["Edit", "Open booking"], DockKeys.Select(k => k.Label));
        Assert.NotEmpty(cut.FindAll(".ev-draft-plate"));
    }

    [Fact]
    public void NonOwnerSignedIn_NeverSeesCloneKey()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", Guid.NewGuid(), 8, 4, "BookingOpen", null, null));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        // The dock is loaded (its own «Назад» is there) before the absence means anything.
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotEmpty(dock.Current?.Keys ?? []));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Duplicate");
    }

    [Fact]
    public async Task CloneKey_OpensTheStudioCreateForm_WithTheSourceId_AndCreatesNothing()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Duplicate"));
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Duplicate").OnClick.InvokeAsync());

        Assert.EndsWith($"/admin/schedule/new?from={id}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task OwningPractitioner_OfAPastVenuelessSlot_SeesCloneKey_NotEdit_AndItOpensTheWizard()
    {
        var id = Guid.NewGuid();
        var ownerActorId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(
            SlotId: id, Title: "Особисте заняття", StartUtc: Start, EndUtc: Start.AddHours(1),
            StudioName: string.Empty, TenantId: null, InstructorDisplayName: string.Empty, InstructorActorId: null,
            Capacity: 8, Booked: 0, Status: "BookingOpen", HallName: null, PriceKopecks: null,
            OwnerActorId: ownerActorId));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(ownerActorId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Duplicate"));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Edit");

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Duplicate").OnClick.InvokeAsync());
        Assert.EndsWith($"/admin/schedule/new?from={id}", Services.GetRequiredService<NavigationManager>().Uri);   // #10828 7f-3a
    }

    [Fact]
    public void NonOwner_OfAVenuelessSlot_NeverSeesCloneKey()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(
            SlotId: id, Title: "Особисте заняття", StartUtc: Start, EndUtc: Start.AddHours(1),
            StudioName: string.Empty, TenantId: null, InstructorDisplayName: string.Empty, InstructorActorId: null,
            Capacity: 8, Booked: 0, Status: "BookingOpen", HallName: null, PriceKopecks: null,
            OwnerActorId: Guid.NewGuid()));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotEmpty(dock.Current?.Keys ?? []));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Duplicate");
    }

    // #6523 — a venue-less slot (TenantId null) used to dead-end into the generic error state for EVERY
    // viewer, because GetAsync itself threw before this fix. Its own owning practitioner (SlotOwner.
    // Practitioner, carried here as OwnerActorId — InstructorActorId is always null for a venue-less slot,
    // #2719) gets a coherent view: no error, «Редагувати» on the dock, no hero studio/follow block (there
    // is no studio), and none of the tenant-scoped keys nothing is wired to honour yet.
    [Fact]
    public void OwningPractitioner_OfVenuelessSlot_SeesEditKey_NoErrorNoStudioBlock_NoOtherKeys()
    {
        var id = Guid.NewGuid();
        var ownerActorId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(
            SlotId: id, Title: "Особисте заняття", StartUtc: Upcoming, EndUtc: Upcoming.AddHours(1),
            StudioName: string.Empty, TenantId: null, InstructorDisplayName: string.Empty, InstructorActorId: null,
            Capacity: 8, Booked: 0, Status: "BookingOpen", HallName: null, PriceKopecks: null,
            OwnerActorId: ownerActorId));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(ownerActorId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain("Detail.LoadError", cut.Markup);
        Assert.Contains(dock.AllKeys(), k => k.Label == "Edit");
        Assert.Contains(dock.AllKeys(), k => k.Label == "Cancel");   // #8251 — EventTeacher: the board's third key
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label is "Book" or "Join waitlist" or "Reschedule" or "Conduct" or "Duplicate" or "Back");
    }

    // #10828 layer 3g (D52-X43, boards EventOwnerSolo / DeskEventOwnerSolo) — the owner of a class that has NO studio is shown the owner view in the form of her own class, not the old body: no space name, no row of
    // herself, the typed place on the date line, and the dock keeps what is wired for such a class.
    [Fact]
    public void TheOwnerOfAClassWithNoStudio_SeesHerOwnClassView_NotTheOldBody()
    {
        var id = Guid.NewGuid();
        var ownerActorId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(
            SlotId: id, Title: "Йога в парку", StartUtc: Upcoming, EndUtc: Upcoming.AddHours(1),
            StudioName: string.Empty, TenantId: null, InstructorDisplayName: "Олена Коваль", InstructorActorId: null,
            Capacity: 8, Booked: 1, Status: "BookingOpen", HallName: null, PriceKopecks: null,
            OwnerActorId: ownerActorId, Location: "Парк Шевченка"));
        var roster = new FlowOS.Web.Booking.ClassRosterView(
            FlowOS.Web.Booking.ClassRosterRole.LeaderAndSpace, 8, 1, 0, 0, 0, 0, null,
            [new FlowOS.Web.Booking.ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Анна Мороз", false, "Confirmed", null, FlowOS.Web.Components.Shared.BookingPaymentMark.None, null)], []);
        Services.AddScoped<FlowOS.Web.Booking.IOwnClassRosterClient>(_ => new FakeOwnClassRosterClient(roster));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(ownerActorId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Empty(cut.FindAll(".ev-hero, .ev-where"));
        Assert.Empty(cut.FindAll(".eov-face--leader"));
        Assert.Contains("Your class", cut.Find(".eov-eyebrow").TextContent);
        Assert.Contains("Парк Шевченка", cut.Find(".eov-when").TextContent);
        Assert.Contains("Анна Мороз", cut.Find(".eov").TextContent);
        // A class with no price has no sum cell: three numbers, not four.
        Assert.Equal(3, cut.FindAll(".eov-strip .eov-cell").Count);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Edit");
    }

    // #11577 layer 1 (board EventOwnerSolo) — «+ Додати» in the heading of «Записані» of her own class: it opens the sheet of HER students, with no phone door and no space in the footnote, and books the ticked one.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderOwnClass(FakeLeaderAddClient fake)
    {
        var id = Guid.NewGuid();
        var ownerActorId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(
            SlotId: id, Title: "Йога в парку", StartUtc: Upcoming, EndUtc: Upcoming.AddHours(1),
            StudioName: string.Empty, TenantId: null, InstructorDisplayName: "Олена Коваль", InstructorActorId: null,
            Capacity: 8, Booked: 1, Status: "BookingOpen", HallName: null, PriceKopecks: null,
            OwnerActorId: ownerActorId, Location: "Парк Шевченка"));
        var roster = new FlowOS.Web.Booking.ClassRosterView(
            FlowOS.Web.Booking.ClassRosterRole.LeaderAndSpace, 8, 1, 0, 0, 0, 0, null,
            [new FlowOS.Web.Booking.ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Анна Мороз", false, "Confirmed", null, FlowOS.Web.Components.Shared.BookingPaymentMark.None, null)], []);
        Services.AddScoped<FlowOS.Web.Booking.IOwnClassRosterClient>(_ => new FakeOwnClassRosterClient(roster));
        Services.AddScoped<FlowOS.Web.Booking.ILeaderAddClient>(_ => fake);
        JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}").SetupVoid("bringIntoView", _ => true).SetVoidResult();
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(ownerActorId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
    }

    [Fact]
    public void TheOwnerOfAClassWithNoStudio_AddsFromHerOwnStudents_WithNoPhoneTab()
    {
        var fake = new FakeLeaderAddClient(students: [Own("Олена Коваль")], spaceName: string.Empty, phoneAllowed: false);
        var cut = RenderOwnClass(fake);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.eov-add")));
        Assert.True(fake.RefusalCalls >= 1);
        cut.Find("button.eov-add").Click();

        cut.WaitForAssertion(() => Assert.Contains("Олена Коваль", cut.Find(".la").TextContent));
        Assert.Empty(cut.FindAll(".la .flow-segmented, .la-phone, .la-foot"));
    }

    // Found live as vstand.solo (#11577): with nobody in her list the sheet said «Запишіть людину за телефоном» — a door that does not exist for a class with no studio.
    [Fact]
    public void TheOwnersEmptyList_DoesNotSendHerToAPhoneDoorThatIsNotThere()
    {
        var cut = RenderOwnClass(new FakeLeaderAddClient(students: [], spaceName: string.Empty, phoneAllowed: false));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.eov-add")));
        cut.Find("button.eov-add").Click();

        cut.WaitForAssertion(() => Assert.Contains("appear here", cut.Find(".la-empty").TextContent));
        Assert.DoesNotContain("phone", cut.Find(".la-empty").TextContent);
    }

    // #11577 layer 2 (board EventOwnerSolo) — «Розсилка · Змінити · Скасувати»: her own class has «Розсилка» FIRST, it opens the step through her own client (no space, no tenant), and the dock sends once there is text.
    [Fact]
    public async Task TheOwnerOfAClassWithNoStudio_HasBroadcastFirst_AndSendsToHerBookedPeopleAsHerself()
    {
        var broadcast = new FakeOwnClassBroadcastClient(recipients: 2);
        Services.AddScoped<FlowOS.Web.Conversations.IOwnClassBroadcastClient>(_ => broadcast);
        // The step injects both clients; this class has no studio, so the studio one must never be asked.
        var studio = new FakeSendToBooked(withAccount: 9, withoutAccount: 9);
        Services.AddScoped<FlowOS.Web.Conversations.ISendToBookedClient>(_ => studio);
        var cut = RenderOwnClass(new FakeLeaderAddClient());
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Broadcast"));
        Assert.Equal(["Broadcast", "Edit", "Cancel"], dock.AllKeys().Select(k => k.Label).Where(l => l is "Broadcast" or "Edit" or "Cancel"));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Broadcast").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal("2 people", cut.Find(".wtb-to-count").TextContent));
        Assert.Empty(cut.FindAll(".wtb-noaccount"));
        cut.Find(".wtb-field").Input("Завтра беремо килимки");
        cut.WaitForAssertion(() => Assert.True(dock.AllKeys().First(k => k.Label == "Send to 2 people").Enabled));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Send to 2 people").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal("Sent to 2 people", cut.Find(".wtb-outcome").TextContent));
        Assert.Equal(["Завтра беремо килимки"], broadcast.Sent);
        Assert.Equal(0, studio.Sends);
    }

    // #11577 (boards PayOnSiteSolo / DeskPayOnSiteSolo, D52-X43a) — a seat of her own PRICED class that is not marked offers «на місці»; it opens «Прийняти оплату» with the person, the class's price and ONE way,
    // and the dock's «Відмітити» marks it through her own client.
    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, FakeOwnClassPaymentClient Pay, Guid BookingId) RenderOwnClassWithAnUnpaidSeat(long? price)
    {
        var id = Guid.NewGuid();
        var ownerActorId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(
            SlotId: id, Title: "Йога в парку", StartUtc: Upcoming, EndUtc: Upcoming.AddHours(1),
            StudioName: string.Empty, TenantId: null, InstructorDisplayName: "Олена Коваль", InstructorActorId: null,
            Capacity: 8, Booked: 1, Status: "BookingOpen", HallName: null, PriceKopecks: price,
            OwnerActorId: ownerActorId, Location: "Парк Шевченка"));
        var roster = new FlowOS.Web.Booking.ClassRosterView(
            FlowOS.Web.Booking.ClassRosterRole.LeaderAndSpace, 8, 1, 0, 0, 0, 0, price is > 0 ? 0 : null,
            [new FlowOS.Web.Booking.ClassRosterRow(bookingId, Guid.NewGuid(), "Тетяна Гнатюк", false, "Confirmed", null, FlowOS.Web.Components.Shared.BookingPaymentMark.None, null)], []);
        Services.AddScoped<FlowOS.Web.Booking.IOwnClassRosterClient>(_ => new FakeOwnClassRosterClient(roster));
        var pay = new FakeOwnClassPaymentClient(FlowOS.Web.Booking.OwnClassPayResult.Marked);
        Services.AddScoped<FlowOS.Web.Booking.IOwnClassPaymentClient>(_ => pay);
        JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}").SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(ownerActorId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        return (cut, pay, bookingId);
    }

    [Fact]
    public async Task AnUnpaidSeatOfHerPricedClass_OffersOnTheSpot_OpensTheStep_AndTheDockMarksIt()
    {
        var (cut, pay, bookingId) = RenderOwnClassWithAnUnpaidSeat(price: 30_000);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.eov-pay--tap")));
        Assert.Contains("unpaid", cut.Find(".eov-row .eov-badge--owed").TextContent);

        cut.Find("button.eov-pay--tap").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Тетяна Гнатюк", cut.Find(".ocp-name").TextContent);
            Assert.Contains("300", cut.Find(".ocp-sum-value").TextContent);
            Assert.Single(cut.FindAll(".ocp-way"));
            Assert.Contains("Cash", cut.Find(".ocp-way").TextContent);
            Assert.True(dock.AllKeys().Single(k => k.Label == "Mark").Enabled);
        });

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Mark").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ocp")));
        Assert.Equal([bookingId], pay.Marked.Select(m => m.BookingId));
        Assert.Contains("Marked as paid.", cut.Markup);
    }

    // A free class carries no mark (#5622): there is nothing to tap.
    [Fact]
    public void AFreeClass_OffersNoOnTheSpot()
    {
        var (cut, _, _) = RenderOwnClassWithAnUnpaidSeat(price: null);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov-row")));
        Assert.Empty(cut.FindAll("button.eov-pay--tap"));
        Assert.Empty(cut.FindAll(".eov-badge--owed"));
    }

    // #11577 layer 5 (board EventOwnerSolo, keys «Розсилка · Змінити · Скасувати») — «Скасувати» of her own class that has no studio is a step of the sheet, not the edit page: the question, the reason that the
    // confirm waits for, and the cancel sent under NO tenant (the booked are told by the outbox, which a live pass as vstand.solo confirmed: every active booking cancelled, one notice each).
    [Fact]
    public async Task CancellingHerOwnClassWithNoStudio_IsAStepOfTheSheet_AndSendsTheReasonUnderNoTenant()
    {
        var cut = RenderOwnClass(new FakeLeaderAddClient());
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Cancel"));
        Assert.Equal(["Broadcast", "Edit", "Cancel"], dock.AllKeys().Select(k => k.Label).Where(l => l is "Broadcast" or "Edit" or "Cancel"));

        await OpenTheCancelStepAsync(cut);

        Assert.Contains("Cancel this class?", cut.Markup);
        // The class has no order, so nothing is recorded as owed back and the line must not say so (found live as vstand.solo).
        Assert.Contains("the people booked will be notified", cut.Markup);
        Assert.DoesNotContain("owed back", cut.Markup);
        Assert.False(DockKeys[1].Enabled);
        await cut.InvokeAsync(() => cut.Find("input.ev-reason").Input("Teacher is ill"));
        cut.WaitForAssertion(() => Assert.True(DockKeys[1].Enabled));
        Assert.Empty(_fake!.CancelledClasses);

        await cut.InvokeAsync(DockKeys[1].OnClick.InvokeAsync);

        var call = Assert.Single(_fake!.CancelledClasses);
        Assert.Null(call.Tenant);
        Assert.Equal("Teacher is ill", call.Reason);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fcs")));
    }

    [Fact]
    public void WhenHerOwnClassCannotTakeMore_PressingAddSaysWhy_AndOpensNoSheet()
    {
        var cut = RenderOwnClass(new FakeLeaderAddClient(refusal: "booking.class_is_full"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.eov-add")));
        cut.Find("button.eov-add").Click();

        cut.WaitForAssertion(() => Assert.Contains("The class is full.", cut.Find(".eov").TextContent));
        Assert.Empty(cut.FindAll(".la"));
    }

    // #11584 (boards EventOwnerSoloDraft / Cancelled / Past, D52-X43) — a draft, a cancelled and a finished class of hers have their own state in the owner view, not the old body: the eyebrow, what the board draws
    // under the date line, and the keys the domain still accepts.
    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, ShellDockState Dock) RenderOwnClassState(string status, bool finished, long? price = null, bool seatPaid = true)
    {
        var id = Guid.NewGuid();
        var ownerActorId = Guid.NewGuid();
        var start = finished ? StartedClass : Upcoming;
        UseClient(new EventDetailViewModel(
            SlotId: id, Title: "Йога в парку", StartUtc: start, EndUtc: start.AddHours(1),
            StudioName: string.Empty, TenantId: null, InstructorDisplayName: "Олена Коваль", InstructorActorId: null,
            Capacity: 8, Booked: 0, Status: status, HallName: null, PriceKopecks: price,
            OwnerActorId: ownerActorId, Location: "Парк Шевченка"));
        var marked = price is not null && seatPaid ? FlowOS.Web.Components.Shared.BookingPaymentMark.Paid : FlowOS.Web.Components.Shared.BookingPaymentMark.None;
        var rows = status == "Cancelled"
            ? new List<FlowOS.Web.Booking.ClassRosterRow>()
            : [new FlowOS.Web.Booking.ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Анна Мороз", false, "Confirmed", null, marked, null, PaidKopecks: price ?? 0)];
        Services.AddScoped<FlowOS.Web.Booking.IOwnClassRosterClient>(_ => new FakeOwnClassRosterClient(new FlowOS.Web.Booking.ClassRosterView(
            FlowOS.Web.Booking.ClassRosterRole.LeaderAndSpace, 8, rows.Count, 0, price is not null && seatPaid ? rows.Count : 0, 0, 0, price is not null ? (seatPaid ? price * rows.Count : 0) : null, rows, [])));
        JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}").SetupVoid("bringIntoView", _ => true).SetVoidResult();

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(ownerActorId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        return (cut, dock);
    }

    // #11698 (boards EventOwnerRented / DeskEventOwnerRented / EventOwnerRentedDraft) — the owner of a class held in a hall she rents is shown the view of her own class, with «hall · space» as the place;
    // she acts on it as a person, under no tenant, although the class carries the studio's.
    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, ShellDockState Dock, FakeOwnClassRosterClient Rosters, Guid SlotId) RenderRentedOwnClass(
        string status = "BookingOpen", bool answers = true, bool viewerIsOwner = true, bool draftNotPlacedYet = false, EventAccessResult? access = null, bool ended = false, FakeWalkInPaymentClient? pay = null, FlowOS.Web.Booking.IOwnClassRosterClient? reads = null,
        EventDetailIntent intent = EventDetailIntent.None, Guid? intentBooking = null)
    {
        var start = ended ? Upcoming.AddDays(-14) : Upcoming;
        var id = Guid.NewGuid();
        var ownerActorId = Guid.NewGuid();
        var studio = Guid.NewGuid();
        const string place = "Камерний зал · Простір Дихання";
        // The owner is also the class's instructor: the leader's doors (the roster, «+ Додати», «Не зможете прийти?») must not take her.
        UseClient(draftNotPlacedYet
            ? new EventDetailViewModel(
                SlotId: id, Title: "Ранкова йога", StartUtc: Upcoming, EndUtc: Upcoming.AddHours(1),
                StudioName: string.Empty, TenantId: null, InstructorDisplayName: "Олена Коваль", InstructorActorId: null,
                Capacity: 10, Booked: 0, Status: status, HallName: null, PriceKopecks: 30_000, OwnerActorId: ownerActorId, RentedPlace: place)
            : new EventDetailViewModel(
                SlotId: id, Title: "Ранкова йога", StartUtc: start, EndUtc: start.AddHours(1),
                StudioName: "Простір Дихання", TenantId: studio, InstructorDisplayName: "Олена Коваль", InstructorActorId: ownerActorId,
                Capacity: 10, Booked: 1, Status: status, HallName: "Камерний зал", PriceKopecks: 30_000, StudioSlug: "dykhannia",
                RentedOwnerActorId: ownerActorId, RentedPlace: place));
        // Registered after UseClient, which registers the null one.
        if (pay is not null)
            Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => pay);
        var rosters = new FakeOwnClassRosterClient(answers
            ? new FlowOS.Web.Booking.ClassRosterView(
                FlowOS.Web.Booking.ClassRosterRole.LeaderAndSpace, 10, 1, 0, 0, 0, 0, 0,
                [
                    new FlowOS.Web.Booking.ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Тетяна Гнатюк", false, "Confirmed", null, FlowOS.Web.Components.Shared.BookingPaymentMark.AwaitingPayment, null),
                    // A seat that owes nothing (free when booked, a trial, a membership visit) carries no mark.
                    new FlowOS.Web.Booking.ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Анна Мороз", false, "Confirmed", null, FlowOS.Web.Components.Shared.BookingPaymentMark.None, null),
                ], [])
            : null);
        Services.AddScoped(_ => reads ?? rosters);
        Services.AddScoped<FlowOS.Web.Booking.ILeaderAddClient>(_ => new FakeLeaderAddClient(students: [], spaceName: string.Empty, phoneAllowed: false));
        // The access an instructor of the class is given, so «Не зможете прийти?» would be offered to her as a leader.
        Services.AddSingleton(Substitute.For<ISubstitutionClient>());
        UseFollowerDetail(access ?? LeaderAccess);
        JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}").SetupVoid("bringIntoView", _ => true).SetVoidResult();

        var viewer = viewerIsOwner ? ownerActorId : Guid.NewGuid();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(viewer))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true).Add(p => p.Intent, intent).Add(p => p.IntentBookingId, intentBooking)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        return (cut, dock, rosters, id);
    }

    [Fact]
    public void TheOwnerOfAClassInARentedHall_SeesHerOwnClassView_WithTheHallAndSpaceAsThePlace()
    {
        var (cut, dock, _, _) = RenderRentedOwnClass();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Empty(cut.FindAll(".ev-hero, .ev-where, .eov-face--leader, [data-testid=leader-cannot-come]"));
        var eyebrow = cut.Find(".eov-eyebrow").TextContent;
        Assert.Contains("Your class", eyebrow);
        Assert.DoesNotContain("Простір Дихання", eyebrow);
        Assert.EndsWith("· Камерний зал · Простір Дихання", cut.Find(".eov-when").TextContent);
        Assert.Equal(["Broadcast", "Edit", "Cancel"], dock.AllKeys().Select(k => k.Label).ToArray());
        Assert.Single(cut.FindAll("button.eov-add"));
        // A seat here is paid through an order: «не оплачено» stands only on a seat whose order is owed, and the mark of a class with no studio is not offered.
        var owed = Assert.Single(cut.FindAll(".eov-row"), row => row.QuerySelector(".eov-badge--owed") is not null);
        Assert.Contains("Тетяна Гнатюк", owed.TextContent);
        Assert.Equal(2, cut.FindAll(".eov-row").Count);
        Assert.Same(owed, Assert.Single(cut.FindAll("button.eov-pay--tap")).ParentElement);
    }

    // #11720 — «Дублювати» of a finished or cancelled class of her own in a hall she rents opens the WIZARD (it can take the rented hall), where the flat create form could only hold an address.
    [Theory]
    [InlineData("BookingOpen", true)]
    [InlineData("Cancelled", false)]
    public async Task TheDuplicateKeyOfAClassInARentedHall_OpensTheWizard(string status, bool ended)
    {
        var (cut, dock, _, slotId) = RenderRentedOwnClass(status: status, ended: ended);
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Duplicate"));
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Duplicate").OnClick.InvokeAsync());

        Assert.EndsWith($"/admin/schedule/new?from={slotId}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // The access an owner who is not the instructor gets when she follows the space of the hall: «follows only».
    [Fact]
    public void AnOwnerWhoFollowsTheSpaceOfTheHall_StillSeesHerOwnClass_NotTheFollowersSheet()
    {
        var (cut, dock, _, _) = RenderRentedOwnClass(access: FollowsOnly);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Empty(cut.FindAll(".efv"));
        Assert.Equal(["Broadcast", "Edit", "Cancel"], dock.AllKeys().Select(k => k.Label).ToArray());
    }

    [Fact]
    public async Task TheOwnerOfAClassInARentedHall_CancelsItAsHerself_AndIsToldTheMoneyIsOwedBack()
    {
        var (cut, dock, _, slotId) = RenderRentedOwnClass();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Cancel"));

        await OpenTheCancelStepAsync(cut);
        Assert.Contains("owed back", cut.Markup);
        await cut.InvokeAsync(() => cut.Find("input.ev-reason").Input("Teacher is ill"));
        cut.WaitForAssertion(() => Assert.True(DockKeys[1].Enabled));
        await cut.InvokeAsync(DockKeys[1].OnClick.InvokeAsync);

        var call = Assert.Single(_fake!.CancelledClasses);
        Assert.Null(call.Tenant);
        Assert.Equal(slotId, call.SlotId);
        // The list of paid bookings is the studio's view, with its clients' names: it is not read for a renter.
        Assert.Empty(_fake.PaidBookingReads);
        Assert.Empty(cut.FindAll(".ev-paid-head"));
    }

    [Fact]
    public async Task TheOwnerOfAClassInARentedHall_ChangesItOnHerOwnEditPage()
    {
        var (cut, dock, _, slotId) = RenderRentedOwnClass();

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Edit").OnClick.InvokeAsync());

        Assert.EndsWith($"/practitioner/events/{slotId}/edit", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task TheOwnerOfAClassInARentedHall_WritesToTheBookedAsHerself()
    {
        var broadcast = new FakeOwnClassBroadcastClient(recipients: 1);
        Services.AddScoped<FlowOS.Web.Conversations.IOwnClassBroadcastClient>(_ => broadcast);
        var studio = new FakeSendToBooked(withAccount: 9, withoutAccount: 9);
        Services.AddScoped<FlowOS.Web.Conversations.ISendToBookedClient>(_ => studio);
        var (cut, dock, _, _) = RenderRentedOwnClass();

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Broadcast").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(1, broadcast.Previews));
        Assert.Empty(cut.FindAll(".wtb-noaccount"));
        Assert.Equal(0, studio.Sends);
    }

    // #11718 (owner 29.11) — the renter of the hall a moved class is held in chooses its new time, inside what she rents: the key is hers, and it opens the form on her own page for the class.
    [Fact]
    public async Task AMovedClassInARentedHall_OffersTheRenterTheNewTimeKey_AndKeepsItsOtherKeys()
    {
        var (cut, dock, _, slotId) = RenderRentedOwnClass(status: "MovedPending");

        var keys = dock.AllKeys().ToArray();
        Assert.Equal(4, keys.Length);
        var newTime = Assert.Single(keys, k => k.IconName == "swap");
        Assert.Equal(["Broadcast", "Edit", "Cancel"], keys.Where(k => k != newTime).Select(k => k.Label).ToArray());

        await cut.InvokeAsync(() => newTime.OnClick.InvokeAsync());
        Assert.EndsWith($"/practitioner/events/{slotId}/edit?newTime=1", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // The key is for a class that is waiting for its time: a class of the same rented hall that is simply open has none.
    [Fact]
    public void AnOpenClassInARentedHall_OffersNoNewTimeKey()
    {
        var (_, dock, _, _) = RenderRentedOwnClass();

        Assert.DoesNotContain(dock.AllKeys(), k => k.IconName == "swap");
    }

    // #11698 layer 4 (boards PayOnSiteRented / DeskPayOnSiteRented, D52-X48 / X49) — the unpaid seat of her class in a rented hall offers «на місці», which opens «Прийняти оплату» of that booking: her own payment
    // step, not the mark of a class with no studio. A seat that owes nothing offers nothing.
    private static FakeWalkInPaymentClient RentedSeatPayment() => new()
    {
        NextRequest = new(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 30_000, HasOnlineRail: true, PractitionerPayee: true),
    };

    [Fact]
    public async Task AnUnpaidSeatOfHerRentedClass_OpensHerPayStep_ForThatBooking()
    {
        var pay = RentedSeatPayment();
        var (cut, dock, rosters, _) = RenderRentedOwnClass(pay: pay);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.eov-pay--tap")));
        Assert.Contains("Тетяна Гнатюк", cut.Find("button.eov-pay--tap").ParentElement!.TextContent);

        await cut.InvokeAsync(() => cut.Find("button.eov-pay--tap").Click());

        cut.WaitForAssertion(() => Assert.Equal("Тетяна Гнатюк", cut.Find(".ev-pay-name").TextContent));
        Assert.Equal("Take payment", cut.Find(".ev-pay-eyebrow").TextContent);
        Assert.StartsWith("Ранкова йога · ", cut.Find(".ev-pay-about").TextContent);
        Assert.Contains("single class · you can change it", cut.Markup);
        Assert.DoesNotContain("during close", cut.Markup);
        Assert.Equal(FlowOS.Web.Attendance.ClassPaymentSubject.Booking(rosters.Answer!.Rows[0].BookingId), pay.RequestedSubject);
        // No terminal of her own: QR and cash only (D52-X49).
        Assert.Equal(2, cut.FindAll("button.ev-paymethod").Count);
        Assert.Equal(["Cancel", "Next"], dock.AllKeys().Select(k => k.Label).ToArray());
    }

    // #11704 (D52-X47) — «Прийняти оплату» of her own «не оплачено» row in «Потребує дії» opens the same step as «на місці» of the seat. With the release flag off the class is not drawn as hers (the list answers
    // nothing), and the money is still hers: the step opens all the same, and the payment client decides who may take it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HerUnpaidRow_OpensThePayStepOfThatBooking(bool listAnswers)
    {
        var pay = RentedSeatPayment();
        pay.NextRequest = pay.NextRequest! with { PayerName = "Неля Унич" };
        var booking = Guid.NewGuid();

        var (cut, _, _, _) = RenderRentedOwnClass(pay: pay, answers: listAnswers, intent: EventDetailIntent.AcceptPayment, intentBooking: booking);

        cut.WaitForAssertion(() => Assert.Equal("Take payment", cut.Find(".ev-pay-eyebrow").TextContent));
        Assert.Equal(FlowOS.Web.Attendance.ClassPaymentSubject.Booking(booking), pay.RequestedSubject);
        // The booking of the row is not on the list (or there is no list): the person is still named.
        cut.WaitForAssertion(() => Assert.Equal("Неля Унич", cut.Find(".ev-pay-name").TextContent));
    }

    [Fact]
    public async Task TheUnpaidRowsIntent_OpensNothingForSomebodyElse()
    {
        var pay = RentedSeatPayment();

        var (cut, _, _, _) = RenderRentedOwnClass(pay: pay, viewerIsOwner: false, intent: EventDetailIntent.AcceptPayment, intentBooking: Guid.NewGuid());
        await cut.InvokeAsync(() => { });

        Assert.Empty(cut.FindAll(".ev-pay-eyebrow"));
        Assert.Null(pay.RequestedSubject);
    }

    [Fact]
    public async Task CashForARentedSeat_IsRecorded_AndHerOwnListIsReadAgain()
    {
        var pay = RentedSeatPayment();
        var studioList = new FakeClassRosterClient(null);
        Services.AddScoped<FlowOS.Web.Booking.IClassRosterClient>(_ => studioList);
        var (cut, dock, rosters, _) = RenderRentedOwnClass(pay: pay);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.eov-pay--tap")));
        await cut.InvokeAsync(() => cut.Find("button.eov-pay--tap").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));

        await cut.InvokeAsync(() => cut.FindAll("button.ev-paymethod").Last().Click());
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Next").OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Equal(30_000, pay.CashAmount));
        Assert.Equal(pay.RequestedSubject, pay.CashSubject);

        var reads = rosters.Calls;
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Done").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Equal(reads + 1, rosters.Calls);
        Assert.Equal(0, studioList.Calls);
    }

    // The list read after «Done» belongs to the class it was asked for: a person who opened another class meanwhile keeps that one's list.
    [Fact]
    public async Task AListReadThatLandsAfterAnotherClassWasOpened_IsDropped()
    {
        static FlowOS.Web.Booking.ClassRosterView ListOf(string name) => new(
            FlowOS.Web.Booking.ClassRosterRole.LeaderAndSpace, 10, 1, 0, 0, 0, 0, 0,
            [new FlowOS.Web.Booking.ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), name, false, "Confirmed", null, FlowOS.Web.Components.Shared.BookingPaymentMark.AwaitingPayment, null)], []);

        var slow = new TaskCompletionSource<FlowOS.Web.Booking.ClassRosterView?>();
        var answers = new Queue<Task<FlowOS.Web.Booking.ClassRosterView?>>(
            [Task.FromResult<FlowOS.Web.Booking.ClassRosterView?>(ListOf("Тетяна Гнатюк")), slow.Task, Task.FromResult<FlowOS.Web.Booking.ClassRosterView?>(ListOf("Анна Мороз"))]);
        var reads = Substitute.For<FlowOS.Web.Booking.IOwnClassRosterClient>();
        reads.GetAsync(Arg.Any<Guid>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(_ => answers.Dequeue());
        var (cut, dock, _, _) = RenderRentedOwnClass(pay: RentedSeatPayment(), reads: reads);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.eov-pay--tap")));
        await cut.InvokeAsync(() => cut.Find("button.eov-pay--tap").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));

        var left = cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Cancel").OnClick.InvokeAsync());
        var detail = cut.FindComponent<EventDetail>();
        await cut.InvokeAsync(() => detail.Instance.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(EventDetail.SlotId)] = Guid.NewGuid() })));
        cut.WaitForAssertion(() => Assert.Contains("Анна Мороз", cut.Find(".eov").TextContent));

        slow.SetResult(ListOf("Тетяна Гнатюк"));
        await left;

        cut.WaitForAssertion(() => Assert.Contains("Анна Мороз", cut.Find(".eov").TextContent));
        Assert.DoesNotContain("Тетяна Гнатюк", cut.Find(".eov").TextContent);
        Assert.Empty(answers);
    }

    // Board EventOwnerRentedPast: after the class the unpaid seat still offers «на місці», and a sealed class keeps her list — «Хто прийшов» would leave the money with no door.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFinishedRentedClass_StillOffersToTakeTheUnpaidSeat(bool sealedAttendance)
    {
        if (sealedAttendance)
            Services.AddScoped<FlowOS.Web.Profile.IPastClassClient>(_ => new FakePastClassClient(new FlowOS.Web.Profile.PastClassDto(1, null)));
        var (cut, _, _, _) = RenderRentedOwnClass(ended: true, pay: RentedSeatPayment());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=eov-own-past-strip]")));
        Assert.Empty(cut.FindAll("[data-testid=eov-came-row]"));
        Assert.Equal(2, cut.FindAll(".eov-row").Count);
        Assert.Single(cut.FindAll("button.eov-pay--tap"));
    }

    [Fact]
    public void WhenTheOwnRosterRefuses_TheRentedClassKeepsTheBodyItHadBefore()
    {
        var (cut, dock, rosters, _) = RenderRentedOwnClass(answers: false);

        Assert.True(rosters.Calls >= 1);
        Assert.Empty(cut.FindAll(".eov"));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label is "Edit" or "Cancel");
    }

    [Fact]
    public void AnotherPerson_IsNeverAskedForTheOwnRoster_OfARentedClass()
    {
        var (cut, _, rosters, _) = RenderRentedOwnClass(viewerIsOwner: false);

        Assert.Equal(0, rosters.Calls);
        Assert.Empty(cut.FindAll(".eov"));
    }

    // An owner who also hosts the space keeps the host's own view: the class is read under the space she runs.
    [Fact]
    public void AnOwnerWhoHostsTheSpace_IsNotAskedForTheOwnRoster()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var ownerActorId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId) with { RentedOwnerActorId = ownerActorId });
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());
        var rosters = new FakeOwnClassRosterClient(OwnerLeadsRoster());
        Services.AddScoped<FlowOS.Web.Booking.IOwnClassRosterClient>(_ => rosters);

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(ownerActorId, tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Equal(0, rosters.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheDraftOfHerClassInARentedHall_SaysWhere_AndOpensAsHerself(bool notPlacedYet)
    {
        var (cut, dock, _, slotId) = RenderRentedOwnClass(status: "Draft", draftNotPlacedYet: notPlacedYet);

        var facts = cut.Find(".eov-facts").TextContent;
        Assert.Contains("Камерний зал · Простір Дихання", facts);
        Assert.Equal(["Edit", "Open booking"], dock.AllKeys().Select(k => k.Label).ToArray());

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Open booking").OnClick.InvokeAsync());

        var opened = Assert.Single(_fake!.OpenedClasses);
        Assert.Null(opened.Tenant);
        Assert.Equal(slotId, opened.SlotId);
    }

    // #11644 (D52-S8, boards EventOwnerSolo / EventOwner) — «Поділитися» ends the head line of the owner's sheet of a class that can still be booked, and hands the system share sheet the class's PUBLIC page:
    // /events/{slot}/book for a class with no studio, /s/{slug}/book/{slot} for a studio's. A draft, a cancelled class, a class that has begun and a studio with no public slug have no page to send people to.
    private ShareProbe SetupShare()
    {
        var module = JSInterop.SetupModule($"./js/share.js?v={FlowOS.Web.AssetVersion.Current}");
        module.Setup<string>("shareOrCopy", _ => true).SetResult("shared");
        return new ShareProbe(module);
    }

    private sealed record ShareProbe(BunitJSModuleInterop Module)
    {
        public string? SharedUrl => Module.Invocations["shareOrCopy"] is { Count: 1 } calls ? calls[0].Arguments[0] as string : null;
    }

    [Fact]
    public void TheOwnerOfAClassWithNoStudio_SharesItsPublicPage_FromTheEndOfTheHeadLine()
    {
        var share = SetupShare();
        var (cut, _) = RenderOwnClassState("BookingOpen", finished: false);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov-head .eov-share")));
        cut.Find(".eov-share").Click();

        cut.WaitForAssertion(() => Assert.NotNull(share.SharedUrl));
        Assert.Matches("^https?://[^/]+/events/[0-9a-f-]{36}/book\\?utm_source=link&utm_medium=flowos$", share.SharedUrl);
    }

    private (Guid SlotId, IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut) RenderStudioOwnerView(string? slug)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), "Простір Дихання", tenantId, "Олена Коваль", null, 12, 2, "BookingOpen", "Світлий зал", 30000, StudioSlug: slug));
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());
        return (id, RenderAsHost(id, tenantId));
    }

    [Fact]
    public void TheHostOfAStudiosClass_SharesTheStudiosBookingPageOfIt()
    {
        var share = SetupShare();
        var (id, cut) = RenderStudioOwnerView("my-studio");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov-head .eov-share")));
        cut.Find(".eov-share").Click();

        cut.WaitForAssertion(() => Assert.NotNull(share.SharedUrl));
        Assert.EndsWith($"/s/my-studio/book/{id}?utm_source=link&utm_medium=flowos", share.SharedUrl);
    }

    [Theory]
    [InlineData("Draft", false)]
    [InlineData("Cancelled", false)]
    [InlineData("BookingOpen", true)]
    public void AClassThatCannotBeBooked_HasNoShareKey(string status, bool begun)
    {
        SetupShare();
        var (cut, _) = RenderOwnClassState(status, finished: begun);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Empty(cut.FindAll(".eov-share"));
    }

    [Fact]
    public void TheHostOfAStudioWithNoPublicSlug_HasNoShareKey()
    {
        SetupShare();
        var (_, cut) = RenderStudioOwnerView(slug: null);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Empty(cut.FindAll(".eov-share"));
    }

    [Fact]
    public void TheDraftOfHerClassWithNoStudio_ShowsTheFactsAndTheNote_NoNumbersNoList_AndTheKeysChangeAndOpen()
    {
        var (cut, dock) = RenderOwnClassState("Draft", finished: false, price: 30_000);

        Assert.Single(cut.FindAll(".eov"));
        Assert.Equal("Draft · only you see it", cut.Find(".eov-eyebrow").TextContent);
        var facts = cut.Find(".eov-facts").TextContent;
        Assert.Contains("Парк Шевченка", facts);
        Assert.Contains("300", facts);
        Assert.DoesNotContain("Leads", facts);
        Assert.Contains("not published", cut.Find(".eov-plate").TextContent);
        Assert.Empty(cut.FindAll(".eov-strip, .eov-row"));
        Assert.Equal(["Edit", "Open booking"], dock.AllKeys().Select(k => k.Label).ToArray());
    }

    [Fact]
    public void TheCancelledClassOfHerWithNoStudio_ShowsNoNumbersNoList_AndOnlyDuplicate()
    {
        var (cut, dock) = RenderOwnClassState("Cancelled", finished: false);

        Assert.Equal("Your class · cancelled", cut.Find(".eov-eyebrow").TextContent);
        Assert.Single(cut.FindAll(".eov-dot--cancelled"));
        Assert.Empty(cut.FindAll(".eov-strip, .eov-row, .eov-facts, .eov-plate"));
        Assert.Equal(["Duplicate"], dock.AllKeys().Select(k => k.Label).ToArray());
    }

    [Fact]
    public void TheFinishedClassOfHerWithNoStudio_ShowsBookedPaidAndSum_NoQueueNoAddNoTap_AndBroadcastAndDuplicate()
    {
        var (cut, dock) = RenderOwnClassState("BookingOpen", finished: true, price: 30_000, seatPaid: false);

        Assert.Equal("Your class · finished", cut.Find(".eov-eyebrow").TextContent);
        var strip = cut.Find("[data-testid=eov-own-past-strip]");
        Assert.Equal(3, strip.QuerySelectorAll(".eov-cell").Length);
        Assert.DoesNotContain("queue", strip.TextContent);
        Assert.Contains("booked", strip.TextContent);
        Assert.Contains("paid", strip.TextContent);
        Assert.Contains("Анна Мороз", cut.Find(".eov").TextContent);
        Assert.Contains("unpaid", cut.Find(".eov").TextContent);
        Assert.Empty(cut.FindAll(".eov-add, .eov-pay--tap"));
        Assert.Equal(["Broadcast", "Duplicate"], dock.AllKeys().Select(k => k.Label).ToArray());
    }

    // The same slot, viewed by someone who is NOT its owning practitioner: a coherent read (never the
    // error state), none of the owner's keys, and «Записатися» to the class's own booking page (#12762, board EventStudentSolo).
    [Fact]
    public void NonOwner_OfOpenVenuelessSlot_HasBookKey_ThatOpensItsBookingPage_AndNoOwnerKeys()
    {
        var id = Guid.NewGuid();
        UseClient(VenuelessForStranger(id, Upcoming, booked: 0));

        var cut = RenderAs(id, StudentUser(Guid.NewGuid()));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Book"));
        Assert.DoesNotContain("Detail.LoadError", cut.Markup);
        Assert.NotEmpty(cut.FindAll(".esv"));        // the student sheet of a class with no studio (board EventStudentSolo)
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label is "Edit" or "Join waitlist" or "Cancel" or "Reschedule" or "Conduct");

        cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Book").OnClick.InvokeAsync());
        Assert.EndsWith($"/events/{id}/book", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Theory]
    [InlineData(true, 0)]      // the class has begun
    [InlineData(false, 8)]     // no seat left
    public void NonOwner_OfVenuelessSlot_ThatCannotBeBooked_HasNoBookKey(bool begun, int booked)
    {
        var id = Guid.NewGuid();
        UseClient(VenuelessForStranger(id, begun ? DateTimeOffset.UnixEpoch : Upcoming, booked));

        var cut = RenderAs(id, StudentUser(Guid.NewGuid()));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Book");
    }

    private static EventDetailViewModel VenuelessForStranger(Guid id, DateTimeOffset start, int booked) => new(
        SlotId: id, Title: "Особисте заняття", StartUtc: start, EndUtc: start.AddHours(1),
        StudioName: string.Empty, TenantId: null, InstructorDisplayName: string.Empty, InstructorActorId: null,
        Capacity: 8, Booked: booked, Status: "BookingOpen", HallName: null, PriceKopecks: null,
        OwnerActorId: Guid.NewGuid());

    // ── #6696 — «Переглянути публічно»: the owner's link to the page a client sees. Ownership is the set that
    // may not book the class (#2523/#6523); the destination is the class's own booking page, or for a
    // venue-less slot (no studio, so no /s/{slug}) its slug-less door /events/{id}/book.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderAs(Guid slotId, ClaimsPrincipal user) =>
        Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, slotId).Add(p => p.AsPage, true)));

    [Fact]
    public void PublicLink_NonOwner_NeverSeesIt_OnEitherKindOfSlot()
    {
        // The positive cases above are what give these absences meaning: same models, other viewer.
        var tenantId = Guid.NewGuid();
        var tenantSlot = Guid.NewGuid();
        UseClient(new EventDetailViewModel(tenantSlot, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", Guid.NewGuid(), 8, 4, "BookingOpen", null, null, StudioSlug: "my-studio"));
        var stranger = RenderAs(tenantSlot, StudentUser(Guid.NewGuid()));
        stranger.WaitForAssertion(() => Assert.NotNull(Services.GetRequiredService<ShellDockState>().Current?.Keys));
        Assert.Empty(stranger.FindAll(".ev-public-link"));
    }

    [Fact]
    public void PublicLink_NonOwner_OfAVenuelessSlot_NeverSeesIt()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(
            SlotId: id, Title: "Особисте заняття", StartUtc: Upcoming, EndUtc: Upcoming.AddHours(1),
            StudioName: string.Empty, TenantId: null, InstructorDisplayName: string.Empty, InstructorActorId: null,
            Capacity: 8, Booked: 0, Status: "BookingOpen", HallName: null, PriceKopecks: null,
            OwnerActorId: Guid.NewGuid()));

        var cut = RenderAs(id, StudentUser(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.NotNull(Services.GetRequiredService<ShellDockState>().Current?.Keys));
        Assert.Empty(cut.FindAll(".ev-public-link"));
    }

    [Fact]
    public void PublicLink_OwnerOfAStudioWithNoPublicSlug_SeesNoDeadLink()
    {
        var id = Guid.NewGuid();
        var instructorActorId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", instructorActorId, 8, 4, "BookingOpen", null, null, StudioSlug: null));

        var cut = RenderAs(id, StudentUser(instructorActorId));

        cut.WaitForAssertion(() => Assert.NotNull(Services.GetRequiredService<ShellDockState>().Current?.Keys));
        Assert.Empty(cut.FindAll(".ev-public-link"));
    }

    [Fact]
    public void PublicLink_OwnerOfAClassThatHasEnded_SeesNoLinkToAPageThatRefusesIt()
    {
        var id = Guid.NewGuid();
        var instructorActorId = Guid.NewGuid();
        var past = DateTimeOffset.UtcNow.AddDays(-3);
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", past, past.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", instructorActorId, 8, 4, "BookingOpen", null, null, StudioSlug: "my-studio"));

        var cut = RenderAs(id, StudentUser(instructorActorId));

        cut.WaitForAssertion(() => Assert.NotNull(Services.GetRequiredService<ShellDockState>().Current?.Keys));
        Assert.Empty(cut.FindAll(".ev-public-link"));
    }

    [Fact]
    public void PublicLink_OwnerOfACancelledClass_SeesNoLink()
    {
        var id = Guid.NewGuid();
        var instructorActorId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", instructorActorId, 8, 4, "Cancelled", null, null, StudioSlug: "my-studio"));

        var cut = RenderAs(id, StudentUser(instructorActorId));

        cut.WaitForAssertion(() => Assert.NotNull(Services.GetRequiredService<ShellDockState>().Current?.Keys));
        Assert.Empty(cut.FindAll(".ev-public-link"));
    }

    // ── #6125 — the pre-class «Додати запис» key. Same ownership + not-yet-begun gates as «Редагувати»
    // directly above, so the two tests mirror HostOfThisTenant_SeesEditKeyOnDock_AndNoHeroFollow /
    // HostOfThisTenant_OnBegunClass_SeesNeitherEditKeyNorStudioFollow.
    [Fact]
    public void HostOfThisTenant_OnFutureClass_SeesAddBookingInTheSignUpsHeader_NotOnTheDock()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.eov-add")));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Add booking");
    }

    // ── #7451 (D24-C4) — «Написати записаним»: the host's key, the step it opens, and the dock's «Надіслати M людям».
    private sealed class FakeSendToBooked(int withAccount, int withoutAccount, int failFirst = 0) : FlowOS.Web.Conversations.ISendToBookedClient
    {
        public string? LastText { get; private set; }
        public int Sends { get; private set; }

        public Task<FlowOS.Web.Conversations.ConversationsResult<FlowOS.Web.Conversations.BookedRecipientsView>> PreviewAsync(
            Guid actorId, Guid tenantId, Guid slotId, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<FlowOS.Web.Conversations.BookedRecipientsView>.Success(
                new FlowOS.Web.Conversations.BookedRecipientsView(
                    withAccount, withoutAccount, [.. Enumerable.Range(0, withAccount).Select(i => new FlowOS.Web.Conversations.BookedRecipient(Guid.NewGuid(), $"Person {i}"))])));

        public Task<FlowOS.Web.Conversations.ConversationsResult<FlowOS.Web.Conversations.SendToBookedOutcome>> SendAsync(
            Guid actorId, Guid tenantId, Guid slotId, string? text, CancellationToken cancellationToken)
        {
            Sends++;
            LastText = text;
            if (Sends <= failFirst)
                throw new InvalidOperationException("the send itself failed");
            return Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<FlowOS.Web.Conversations.SendToBookedOutcome>.Success(
                new FlowOS.Web.Conversations.SendToBookedOutcome(withAccount, withoutAccount, [])));
        }
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderHostEvent(Guid id, Guid tenantId, DateTimeOffset start, string status = "BookingOpen", Guid? rentedOwner = null, bool confidential = false)
    {
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", start, start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, status, null, null) with { RentedOwnerActorId = rentedOwner, Confidential = confidential });
        ActivateHostFacet();
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
    }

    [Fact]
    public void HostOfThisTenant_SeesTheWriteToBookedKey_OnAFutureClass()
    {
        var cut = RenderHostEvent(Guid.NewGuid(), Guid.NewGuid(), Upcoming);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Broadcast"));
    }

    // Unlike «Додати запис», it is not time-gated: telling the people booked into a class that has begun is a legitimate message.
    [Fact]
    public void HostOfThisTenant_SeesTheWriteToBookedKey_OnABegunClass()
    {
        var cut = RenderHostEvent(Guid.NewGuid(), Guid.NewGuid(), Start);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Broadcast"));
    }

    [Fact]
    public void ACancelledClass_HasNoWriteToBookedKey()
    {
        var cut = RenderHostEvent(Guid.NewGuid(), Guid.NewGuid(), Upcoming, status: "Cancelled");
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Broadcast");
    }

    // #9041 — the aggregate refuses an edit of a cancelled class (EnsureNotCancelled), so neither «Змінити» nor «+ Додати» may be offered on one.
    [Fact]
    public void ACancelledClass_OffersNeitherEdit_NorAddingABooking()
    {
        var cut = RenderHostEvent(Guid.NewGuid(), Guid.NewGuid(), Upcoming, status: "Cancelled");
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Edit");
        Assert.Empty(cut.FindAll(".eov-add"));
    }

    // #11767, DEC-276 — the hall's host has no studio-client door to the people of a teacher's class held in it, once the actor route holds
    // that class (#11776: Release.Booking.RouteByOwner, or a confidential class); until then the door is there as before.
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void ATeachersClassInTheHostsHall_OffersTheHostAddingABooking_OnlyOffTheActorRoute(bool routeByOwner, bool confidential, bool offered)
    {
        if (routeByOwner)
        {
            Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
                new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.BookingRouteByOwner));
        }

        var cut = RenderHostEvent(Guid.NewGuid(), Guid.NewGuid(), Upcoming, rentedOwner: Guid.NewGuid(), confidential: confidential);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Equal(offered, cut.FindAll(".eov-add").Count > 0);
    }

    [Fact]
    public void ALiveClass_OffersEdit_AndAddingABooking()
    {
        var cut = RenderHostEvent(Guid.NewGuid(), Guid.NewGuid(), Upcoming);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Edit"));
        Assert.NotEmpty(cut.FindAll(".eov-add"));
    }

    [Fact]
    public async Task WriteToBookedKey_OpensTheStep_CountsWhoWillGetIt_AndTheDockSendsOnlyOnceThereIsText()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var fake = new FakeSendToBooked(withAccount: 2, withoutAccount: 1);
        Services.AddScoped<FlowOS.Web.Conversations.ISendToBookedClient>(_ => fake);
        var cut = RenderHostEvent(Guid.NewGuid(), Guid.NewGuid(), Upcoming);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Broadcast"));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Broadcast").OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("3 people", cut.Find(".wtb-to-count").TextContent);
            Assert.Contains("1 without an account", cut.Find(".wtb-noaccount").TextContent);
            var send = dock.AllKeys().First(k => k.Label == "Send to 0 people");
            Assert.False(send.Enabled);
        });

        cut.Find(".wtb-field").Input("Завтра беремо килимки");

        cut.WaitForAssertion(() => Assert.True(dock.AllKeys().First(k => k.Label == "Send to 2 people").Enabled));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Send to 2 people").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal("Sent to 2 people", cut.Find(".wtb-outcome").TextContent));
        Assert.Equal(("Завтра беремо килимки", 1), (fake.LastText, fake.Sends));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label.StartsWith("Send to") && k.Enabled);
    }

    // D24-C3 in the booked step: «Шаблони» pours a template into the step's field, the class and the space are filled, «{{name}}» stays
    // for the host to edit (many people are written to), and nothing is sent by choosing it.
    [Fact]
    public async Task ATemplateChosenInTheBookedStep_BecomesTheDraft_WithTheClassFilled_AndSendsNothing()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var fake = new FakeSendToBooked(withAccount: 2, withoutAccount: 0);
        Services.AddScoped<FlowOS.Web.Conversations.ISendToBookedClient>(_ => fake);
        Services.AddScoped<FlowOS.Web.Conversations.IUserTemplatesClient>(_ => new FakeTemplates(
            new FlowOS.Web.Conversations.UserTemplateRow(Guid.NewGuid(), "Нагадування", "{{name}}, {{class}} у {{space}}", ["name", "class", "space"])));
        var cut = RenderHostEvent(Guid.NewGuid(), Guid.NewGuid(), Upcoming);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Broadcast"));
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Broadcast").OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wtb-tpl")));

        cut.Find(".wtb-tpl").Click();
        cut.WaitForAssertion(() => Assert.Equal("Нагадування", cut.Find(".tp-row-title").TextContent));
        cut.Find(".tp-pick").Click();

        cut.WaitForAssertion(() => Assert.Equal("{{name}}, Ранкова Hatha у My Studio", cut.Find(".wtb-field").GetAttribute("value")));
        Assert.Empty(cut.FindAll(".tp"));
        Assert.Equal(0, fake.Sends);
        cut.WaitForAssertion(() => Assert.True(dock.AllKeys().First(k => k.Label == "Send to 2 people").Enabled));
    }

    private sealed class FakeTemplates(params FlowOS.Web.Conversations.UserTemplateRow[] rows) : FlowOS.Web.Conversations.IUserTemplatesClient
    {
        public Task<FlowOS.Web.Conversations.ConversationsResult<IReadOnlyList<FlowOS.Web.Conversations.UserTemplateRow>>> ListAsync(
            Guid actorId, Guid? actingForSpaceId, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<IReadOnlyList<FlowOS.Web.Conversations.UserTemplateRow>>.Success(rows));

        public Task<FlowOS.Web.Conversations.ConversationsResult<Guid>> CreateAsync(
            Guid actorId, Guid? actingForSpaceId, string? title, string? body, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<FlowOS.Web.Conversations.ConversationsResult<bool>> UpdateAsync(
            Guid actorId, Guid? actingForSpaceId, Guid templateId, string? title, string? body, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<FlowOS.Web.Conversations.ConversationsResult<bool>> DeleteAsync(
            Guid actorId, Guid? actingForSpaceId, Guid templateId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    // K7: the key is the host's alone — a student looking at the same class, and a host of ANOTHER studio, are not offered it.
    [Fact]
    public void AStudent_IsNotOfferedTheWriteToBookedKey()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, null));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.Contains(dock.Current?.Keys ?? [], k => k.Label == "Book"));   // the positive half: the dock is drawn, and still no write-to-booked key
        Assert.DoesNotContain(dock.Current?.Keys ?? [], k => k.Label == "Broadcast");
    }

    [Fact]
    public void AHostOfAnotherStudio_IsNotOfferedTheWriteToBookedKey()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, null));
        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.Contains(dock.Current?.Keys ?? [], k => k.Label == "Book"));   // the positive half: the dock is drawn, and still no write-to-booked key
        Assert.DoesNotContain(dock.Current?.Keys ?? [], k => k.Label == "Broadcast");
    }

    // A failed send keeps the text, says it did not go, and offers the SAME send again; the retry then goes through exactly once.
    [Fact]
    public async Task AFailedSend_KeepsTheText_AndTheRetrySendsItOnce()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var fake = new FakeSendToBooked(withAccount: 2, withoutAccount: 0, failFirst: 1);
        Services.AddScoped<FlowOS.Web.Conversations.ISendToBookedClient>(_ => fake);
        var cut = RenderHostEvent(Guid.NewGuid(), Guid.NewGuid(), Upcoming);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Broadcast"));
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Broadcast").OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wtb-field")));
        cut.Find(".wtb-field").Input("Завтра беремо килимки");
        cut.WaitForAssertion(() => Assert.True(dock.AllKeys().First(k => k.Label == "Send to 2 people").Enabled));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Send to 2 people").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".wtb-outcome")));
        Assert.Equal("Завтра беремо килимки", cut.Find(".wtb-field").GetAttribute("value"));
        cut.WaitForAssertion(() => Assert.True(dock.AllKeys().First(k => k.Label == "Send to 2 people").Enabled));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Send to 2 people").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal("Sent to 2 people", cut.Find(".wtb-outcome").TextContent));
        Assert.Equal(2, fake.Sends);
    }

    // After the outcome the key is dead: a second press of the same key sends nothing.
    [Fact]
    public async Task APressAfterTheOutcome_SendsNothingMore()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var fake = new FakeSendToBooked(withAccount: 2, withoutAccount: 0);
        Services.AddScoped<FlowOS.Web.Conversations.ISendToBookedClient>(_ => fake);
        var cut = RenderHostEvent(Guid.NewGuid(), Guid.NewGuid(), Upcoming);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Broadcast"));
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Broadcast").OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wtb-field")));
        cut.Find(".wtb-field").Input("Привіт");
        cut.WaitForAssertion(() => Assert.True(dock.AllKeys().First(k => k.Label == "Send to 2 people").Enabled));
        var key = dock.AllKeys().First(k => k.Label == "Send to 2 people");

        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wtb-outcome")));
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.Equal(1, fake.Sends);
    }

    [Fact]
    public async Task WhenNoOneBookedHasAnAccount_TheStepSaysSo_AndThereIsNothingToSend()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        Services.AddScoped<FlowOS.Web.Conversations.ISendToBookedClient>(_ => new FakeSendToBooked(withAccount: 0, withoutAccount: 2));
        var cut = RenderHostEvent(Guid.NewGuid(), Guid.NewGuid(), Upcoming);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Broadcast"));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Broadcast").OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("none of those booked has an account", cut.Find(".wtb-empty").TextContent);
            Assert.Empty(cut.FindAll(".wtb-field"));
        });
    }

    [Fact]
    public void HostOfThisTenant_OnBegunClass_SeesNoAddParticipantKey()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        // Start is 2025-06-01 — well in the past, i.e. the class has begun (same fixture as the Edit-key
        // begun-class test above).
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.Contains("My Studio", cut.Find(".eov-eyebrow").TextContent));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Add booking");
    }

    // Opening the key renders an add-participant STEP in this component's own body (component-canon §6b —
    // never a sheet), the same FlowParticipants + FlowClientPicker pair CreateSlotPage's own «Учасники»
    // section already uses. The candidate list already includes an UNLINKED CRM client (no LinkedActorId
    // filter, per the #6125 canon note) — this test seeds one to prove that directly rather than trusting
    // the absence of a filter never added.
    [Fact]
    public async Task AddParticipantDockKey_OpensStepInBody_WithUnlinkedClientCandidate()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        var unlinkedClient = new ClientDto(Guid.NewGuid(), "Ірина", "Коваль", null, null, "Active", GdprConsentGiven: true, IsErased: false);
        var crmClient = new FakeCrmAdminClient();
        crmClient.ClientsByTenant[tenantId] = [unlinkedClient];
        Services.AddScoped<FlowOS.Web.CRM.ICrmAdminClient>(_ => crmClient);
        Services.AddScoped<FlowOS.Web.Booking.IBookingAdminClient>(_ => new FakeBookingAdminClient());

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        await PressAddBookingAsync(cut);

        // Never a sheet — a step in the same body, alongside the roster/reschedule/pay steps (§6b).
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".flow-client-picker")));
        Assert.Empty(cut.FindAll(".ev-sheet"));

        // FlowClientPicker is search-on-click (Searchable="true", never AutoLoad) — trigger it, same as a
        // host would by pressing the picker's own «Search» button.
        var picker = cut.Find(".flow-client-picker");
        await cut.InvokeAsync(() => picker.QuerySelector("button")!.Click());

        // The picker's own search resolves the seeded client — unlinked, no widening needed here (#6125).
        cut.WaitForAssertion(() => Assert.Contains("Ірина", cut.Find(".flow-client-picker").TextContent));
    }

    // ── #6362 — add a person by phone + the code they say aloud ─────────────────────────────────────

    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, FakePhoneAddClient PhoneAdd) RenderHostOnFutureClass(
        FakeWalkInPaymentClient? pay = null)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        Services.AddScoped<FlowOS.Web.CRM.ICrmAdminClient>(_ => new FakeCrmAdminClient());
        Services.AddScoped<FlowOS.Web.Booking.IBookingAdminClient>(_ => new FakeBookingAdminClient());
        var phoneAdd = new FakePhoneAddClient();
        Services.AddScoped<FlowOS.Web.Attendance.IConductorPhoneAddClient>(_ => phoneAdd);
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => pay ?? (FlowOS.Web.Attendance.IWalkInPaymentClient)new NullWalkInPaymentClient());

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        return (cut, phoneAdd);
    }

    // #8251 (EventOwnerAdd) — «Додати запис» is «+ Додати» in the header of «Записані», where the dock key used to be.
    private async Task PressAddBookingAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        var add = cut.WaitForElement("button.eov-add");
        await cut.InvokeAsync(() => add.Click());
    }

    // #8251 (AddByPhoneDone / PayOnSite) — the ways to be paid are rows of «Прийняти оплату», not keys on the dock: the «додана» sheet offers the row, the step offers the three ways and «Скасувати · Далі».
    private async Task OpenPayMethodAsync<T>(IRenderedComponent<T> cut) where T : Microsoft.AspNetCore.Components.IComponent
    {
        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("button.ev-row-link"), b => b.TextContent.Contains("Take payment")));
        var row = cut.FindAll("button.ev-row-link").First(b => b.TextContent.Contains("Take payment"));
        await cut.InvokeAsync(() => row.Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));
    }

    private static IReadOnlyList<AngleSharp.Dom.IElement> PayMethodRows<T>(IRenderedComponent<T> cut) where T : Microsoft.AspNetCore.Components.IComponent
        => [.. cut.FindAll("button.ev-paymethod")];

    private static AngleSharp.Dom.IElement PayMethodRow<T>(IRenderedComponent<T> cut, string title) where T : Microsoft.AspNetCore.Components.IComponent
        => cut.FindAll("button.ev-paymethod").Single(b => b.TextContent.Contains(title));

    private async Task ChoosePayMethodAsync<T>(IRenderedComponent<T> cut, string title) where T : Microsoft.AspNetCore.Components.IComponent
    {
        var row = PayMethodRow(cut, title);
        await cut.InvokeAsync(() => row.Click());
    }

    private async Task PressPayNextAsync<T>(IRenderedComponent<T> cut) where T : Microsoft.AspNetCore.Components.IComponent
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Next" && k.Enabled));
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Next").OnClick.InvokeAsync());
    }

    private async Task PressDockKeyAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string label)
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == label && k.Enabled));
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == label).OnClick.InvokeAsync());
    }

    private async Task OpenPhoneAddAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        await PressAddBookingAsync(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-phone-line")));
        await cut.InvokeAsync(() => cut.Find(".ev-phone-line").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='pa-phone']")));
    }

    // The door is below the picker in the pre-class add step, and it opens a STEP (§6b), never a sheet. Its
    // first confirm waits for a number: an empty field cannot send a code.
    [Fact]
    public async Task AddParticipantStep_OffersThePhoneDoor_WhichWaitsForANumber()
    {
        var (cut, _) = RenderHostOnFutureClass();

        await OpenPhoneAddAsync(cut);

        Assert.Empty(cut.FindAll(".ev-sheet"));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Contains(dock.AllKeys(), k => k.Label == "Send code" && !k.Enabled);
    }

    // The whole happy path through the real component: the number sends a code; a number with no account also
    // asks for the person's name; the code and the name confirm; the result names the person added.
    [Fact]
    public async Task PhoneAdd_SendsTheCode_AsksTheName_AndConfirms()
    {
        var (cut, phoneAdd) = RenderHostOnFutureClass();
        phoneAdd.NextSend = new FlowOS.Web.Attendance.PhoneAddSendResult(FlowOS.Web.Attendance.PhoneAddSendKind.CodeSent, NeedsName: true);
        phoneAdd.NextConfirm = new FlowOS.Web.Attendance.PhoneAddConfirmResult(FlowOS.Web.Attendance.PhoneAddConfirmKind.Added, "Олена Коваль", AsBooking: true);
        await OpenPhoneAddAsync(cut);

        cut.Find("input[name='pa-phone']").Change("+380 67 123 45 67");
        await PressDockKeyAsync(cut, "Send code");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='pa-name']")));
        // FlowLineField's tel backstop normalises the typed number on commit; the client receives that form.
        Assert.Equal("+380671234567", phoneAdd.SentTo);
        Assert.Contains("+380 •• ••• 45 67", cut.Find(".ev-step-title").TextContent);
        // No autofill from THIS device's messages: the code arrives on the other person's phone.
        Assert.Equal("off", cut.Find("input[name='pa-code']").GetAttribute("autocomplete"));

        cut.Find("input[name='pa-name']").Change("Олена Коваль");
        cut.Find("input[name='pa-code']").Change("481207");
        await PressDockKeyAsync(cut, "Confirm");

        cut.WaitForAssertion(() => Assert.Contains("Олена Коваль", cut.Find(".ev-phone-done").TextContent));
        Assert.Equal(("481207", "Олена Коваль"), (phoneAdd.ConfirmedCode, phoneAdd.ConfirmedName));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Contains(dock.AllKeys(), k => k.Label == "Done");
    }

    private async Task ConfirmPhoneAddAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        await OpenPhoneAddAsync(cut);
        cut.Find("input[name='pa-phone']").Change("+380 67 123 45 67");
        await PressDockKeyAsync(cut, "Send code");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='pa-code']")));
        cut.Find("input[name='pa-code']").Change("481207");
        await PressDockKeyAsync(cut, "Confirm");
    }

    // #6397 — before the start the person is a booking, and phase 3 asks for payment against THAT booking's order:
    // the amount the booking owes, prefilled and editable, with «QR для оплати» and «Готівкою» on the dock.
    [Fact]
    public async Task PhoneAdd_BeforeTheStart_OnAPricedClass_OpensPhaseThree_ForTheBooking()
    {
        var booking = Guid.NewGuid();
        var pay = new FakeWalkInPaymentClient
        {
            NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasOnlineRail: true),
        };
        var (cut, phoneAdd) = RenderHostOnFutureClass(pay);
        phoneAdd.NextSend = new FlowOS.Web.Attendance.PhoneAddSendResult(FlowOS.Web.Attendance.PhoneAddSendKind.CodeSent);
        phoneAdd.NextConfirm = new FlowOS.Web.Attendance.PhoneAddConfirmResult(
            FlowOS.Web.Attendance.PhoneAddConfirmKind.Added, "Олена Коваль", AsBooking: true, BookingId: booking);

        await ConfirmPhoneAddAsync(cut);

        // #8251 — «додана · не оплачено» with «Прийняти оплату ›» and «Готово» alone on the dock; the sum and the ways are the next step.
        cut.WaitForAssertion(() => Assert.Contains("not paid · 250,00 ₴", cut.Markup));
        Assert.Equal(FlowOS.Web.Attendance.ClassPaymentSubject.Booking(booking), pay.RequestedSubject);
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Equal(["Done"], dock.AllKeys().Select(k => k.Label));

        await OpenPayMethodAsync(cut);

        Assert.Equal("250,00 ₴", cut.Find("input[name='wi-amount']").GetAttribute("value"));
        Assert.False(PayMethodRow(cut, "QR monobank").HasAttribute("disabled"));
        Assert.False(PayMethodRow(cut, "Cash").HasAttribute("disabled"));
        Assert.Equal(["Cancel", "Next"], dock.AllKeys().Select(k => k.Label));
    }

    // A free class stops at «Added»: the booking is asked about, nothing is owed, and no amount or payment key appears.
    [Fact]
    public async Task PhoneAdd_BeforeTheStart_OnAFreeClass_StopsAtAdded()
    {
        var booking = Guid.NewGuid();
        var pay = new FakeWalkInPaymentClient();
        var (cut, phoneAdd) = RenderHostOnFutureClass(pay);
        phoneAdd.NextSend = new FlowOS.Web.Attendance.PhoneAddSendResult(FlowOS.Web.Attendance.PhoneAddSendKind.CodeSent);
        phoneAdd.NextConfirm = new FlowOS.Web.Attendance.PhoneAddConfirmResult(
            FlowOS.Web.Attendance.PhoneAddConfirmKind.Added, "Олена Коваль", AsBooking: true, BookingId: booking);

        await ConfirmPhoneAddAsync(cut);

        cut.WaitForAssertion(() => Assert.Contains("Олена Коваль", cut.Find(".ev-phone-done").TextContent));
        Assert.Equal(FlowOS.Web.Attendance.ClassPaymentSubject.Booking(booking), pay.RequestedSubject);
        Assert.Empty(cut.FindAll("input[name='wi-amount']"));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label is "Payment QR" or "Cash");
        Assert.Equal(["Done"], dock.AllKeys().Select(k => k.Label));
        Assert.Empty(cut.FindAll("button.ev-row-link"));
    }

    // A number that already has an account asks no name — the account carries one — and the step does not
    // say whose it is until the person has given their code (a name before consent is a phone→name lookup).
    [Fact]
    public async Task PhoneAdd_ForAnExistingAccount_AsksNoName()
    {
        var (cut, phoneAdd) = RenderHostOnFutureClass();
        phoneAdd.NextSend = new FlowOS.Web.Attendance.PhoneAddSendResult(FlowOS.Web.Attendance.PhoneAddSendKind.CodeSent);
        await OpenPhoneAddAsync(cut);

        cut.Find("input[name='pa-phone']").Change("+380 67 123 45 67");
        await PressDockKeyAsync(cut, "Send code");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='pa-code']")));
        Assert.Empty(cut.FindAll("input[name='pa-name']"));
        Assert.Contains("Ask the person to tell you the code", cut.Markup);
    }

    // A refusal is its own sentence (#3408's notice law), and the step stays where it was — no code phase
    // for a number no code was sent to.
    [Fact]
    public async Task PhoneAdd_ANumberHeldElsewhere_IsNamedAsSuch_AndNoCodePhaseOpens()
    {
        var (cut, phoneAdd) = RenderHostOnFutureClass();
        phoneAdd.NextSend = FlowOS.Web.Attendance.PhoneAddSendResult.Refused("phone_held_by_another_sign_in");
        await OpenPhoneAddAsync(cut);

        cut.Find("input[name='pa-phone']").Change("+380 67 123 45 67");
        await PressDockKeyAsync(cut, "Send code");

        cut.WaitForAssertion(() => Assert.Contains("signs in another way", cut.Find(".ev-phone-error").TextContent));
        Assert.Empty(cut.FindAll("input[name='pa-code']"));
    }

    [Fact]
    public async Task PhoneAdd_AWrongCode_SaysSo_AndKeepsTheCodePhase()
    {
        var (cut, phoneAdd) = RenderHostOnFutureClass();
        phoneAdd.NextSend = new FlowOS.Web.Attendance.PhoneAddSendResult(FlowOS.Web.Attendance.PhoneAddSendKind.CodeSent);
        phoneAdd.NextConfirm = FlowOS.Web.Attendance.PhoneAddConfirmResult.Refused("auth.phone_otp_incorrect");
        await OpenPhoneAddAsync(cut);
        cut.Find("input[name='pa-phone']").Change("+380 67 123 45 67");
        await PressDockKeyAsync(cut, "Send code");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='pa-code']")));

        cut.Find("input[name='pa-code']").Change("000000");
        await PressDockKeyAsync(cut, "Confirm");

        cut.WaitForAssertion(() => Assert.Contains("wrong or no longer valid", cut.Find(".ev-phone-error").TextContent));
        Assert.NotEmpty(cut.FindAll("input[name='pa-code']"));
    }

    // ── #6365 — the third door: a visitor who gives no data at all (DEC-057 surrogate) ────────────────

    private async Task OpenVisitorAddAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        await PressAddBookingAsync(cut);
        cut.WaitForAssertion(() => Assert.True(cut.FindAll(".ev-phone-line").Count >= 2));
        // The phone door renders first (#6362); this door is the second line, below it.
        await cut.InvokeAsync(() => cut.FindAll(".ev-phone-line")[1].Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='va-label']")));
    }

    // The door asks for nothing but an optional roster label — no phone field, no name, no code phase —
    // which is the whole point of a visitor who gives no data at all.
    [Fact]
    public async Task AddParticipantStep_OffersTheVisitorDoor_WithNoPersonalFields()
    {
        var (cut, _) = RenderHostOnFutureClass();

        await OpenVisitorAddAsync(cut);

        Assert.Empty(cut.FindAll(".ev-sheet"));
        Assert.Empty(cut.FindAll("input[name='pa-phone']"));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Contains(dock.AllKeys(), k => k.Label == "Add" && k.Enabled);
    }

    // Before the start the visitor is a booking, composed the same two calls AddParticipantFromClient
    // already makes for a picked client — and phase 3 charges that booking's own order (#6397's rule,
    // reused unchanged).
    [Fact]
    public async Task VisitorAdd_BeforeTheStart_OnAPricedClass_OpensPhaseThree_ForTheBooking()
    {
        var pay = new FakeWalkInPaymentClient
        {
            NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasOnlineRail: true),
        };
        var (cut, _) = RenderHostOnFutureClass(pay);

        await OpenVisitorAddAsync(cut);
        cut.Find("input[name='va-label']").Change("Гість 2");
        await PressDockKeyAsync(cut, "Add");

        cut.WaitForAssertion(() => Assert.Contains("not paid · 250,00 ₴", cut.Markup));
        Assert.Equal(FlowOS.Web.Attendance.ClassPaymentSubjectKind.Booking, pay.RequestedSubject!.Value.Kind);
        Assert.Contains("Гість 2", cut.Find(".ev-phone-done").TextContent);
        await OpenPayMethodAsync(cut);
        Assert.Equal("250,00 ₴", cut.Find("input[name='wi-amount']").GetAttribute("value"));
    }

    // Left blank, the label defaults to the domain's own «Гість» (Client.CreateAnonymousVisitor) — never
    // reimplemented here. A free class stops at «Added»: nothing owed, no amount field, no payment key.
    [Fact]
    public async Task VisitorAdd_BeforeTheStart_OnAFreeClass_StopsAtAdded_WithTheDomainsDefaultLabel()
    {
        var (cut, _) = RenderHostOnFutureClass(new FakeWalkInPaymentClient());

        await OpenVisitorAddAsync(cut);
        await PressDockKeyAsync(cut, "Add");

        cut.WaitForAssertion(() => Assert.Contains("Гість", cut.Find(".ev-phone-done").TextContent));
        Assert.Empty(cut.FindAll("input[name='wi-amount']"));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Equal(["Done"], dock.AllKeys().Select(k => k.Label));
        Assert.Empty(cut.FindAll("button.ev-row-link"));
    }

    private sealed class FakePhoneAddClient : FlowOS.Web.Attendance.IConductorPhoneAddClient
    {
        public FlowOS.Web.Attendance.PhoneAddSendResult NextSend { get; set; } =
            new(FlowOS.Web.Attendance.PhoneAddSendKind.CodeSent);
        public FlowOS.Web.Attendance.PhoneAddConfirmResult NextConfirm { get; set; } =
            new(FlowOS.Web.Attendance.PhoneAddConfirmKind.Added, "Учасник");
        public string? SentTo { get; private set; }
        public string? ConfirmedCode { get; private set; }
        public string? ConfirmedName { get; private set; }

        public Task<FlowOS.Web.Attendance.PhoneAddSendResult> SendCodeAsync(Guid slotId, PlatformActorId actor, string phone, CancellationToken cancellationToken)
        {
            SentTo = phone;
            return Task.FromResult(NextSend);
        }

        public Task<FlowOS.Web.Attendance.PhoneAddConfirmResult> ConfirmAsync(
            Guid slotId, PlatformActorId actor, string phone, string code, string? fullName, CancellationToken cancellationToken)
        {
            ConfirmedCode = code;
            ConfirmedName = fullName;
            return Task.FromResult(NextConfirm);
        }
    }

    // #6184 — AddParticipantFromClient used to leave `_model` untouched after a successful booking, so
    // «Вільно X з N» kept showing the pre-add count until an unrelated reload happened to run. It must
    // re-fetch (LoadAsync) the same way every other mutation in EventDetail already does.
    [Fact]
    public async Task AddParticipantFromClient_RefetchesTheClass()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        // The base class's own event-detail-step-scroll.js setup (FlowOSTestContext) never chains
        // .SetVoidResult(), so it hangs on any invocation a later WaitForAssertion actually surfaces —
        // masked in every other test here because none polls again after the step opens. This test polls
        // twice more (after the pick), so it needs its own completed handle (last registration wins).
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();

        var before = new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null);
        var after = before with { Booked = 5 };
        var fakeClient = new FakeEventDetailClient(before) { AdvanceModelAfterCall = (AfterCall: 2, Model: after) };
        Services.AddScoped<IEventDetailClient>(_ => fakeClient);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var client = new ClientDto(Guid.NewGuid(), "Ірина", "Коваль", "irina@example.com", null, "Active", GdprConsentGiven: true, IsErased: false);
        var crmClient = new FakeCrmAdminClient();
        crmClient.ClientsByTenant[tenantId] = [client];
        Services.AddScoped<FlowOS.Web.CRM.ICrmAdminClient>(_ => crmClient);
        Services.AddScoped<FlowOS.Web.Booking.IBookingAdminClient>(_ => new FakeBookingAdminClient());

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        await PressAddBookingAsync(cut);

        var picker = cut.WaitForElement(".flow-client-picker");
        await cut.InvokeAsync(() => picker.QuerySelector("button")!.Click());
        cut.WaitForAssertion(() => Assert.Contains("Ірина", cut.Find(".flow-client-picker").TextContent));

        var pick = cut.Find(".flow-client-picker .fep-result-btn");
        await cut.InvokeAsync(() => pick.Click());

        cut.WaitForAssertion(() => Assert.True(fakeClient.GetAsyncCallCount >= 2, "AddParticipantFromClient must re-fetch the model (LoadAsync), not just notify the parent"));
    }

    // #6245 — the picker's no-match state offers inline create-new-person. Creating one must book
    // through the exact same CreateBookingAsync path a picked existing client uses (no second
    // mechanism), and removing that row must cancel the booking it created, the same as removing a
    // picked-existing-client row already does.
    [Fact]
    public async Task AddParticipant_InlineCreatedClient_BooksAndRemoveCancelsIt()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();

        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        var crmClient = new FakeCrmAdminClient(); // no seeded candidates — the picker's search finds nothing
        Services.AddScoped<FlowOS.Web.CRM.ICrmAdminClient>(_ => crmClient);
        var bookingClient = new FakeBookingAdminClient();
        Services.AddScoped<FlowOS.Web.Booking.IBookingAdminClient>(_ => bookingClient);

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        await PressAddBookingAsync(cut);

        var picker = cut.WaitForElement(".flow-client-picker");
        await cut.InvokeAsync(() => picker.QuerySelector("button")!.Click()); // triggers the empty search

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fcp-create-trigger")));
        await cut.InvokeAsync(() => cut.Find(".fcp-create-trigger").Click());

        cut.Find("input[name=client-picker-create-first-name]").Change("Bohdan");
        cut.Find("input[name=client-picker-create-last-name]").Change("Khmelnytskyi");
        await cut.InvokeAsync(() => cut.Find(".fcp-create-form form").Submit());

        // Booked through the same CreateBookingAsync path AddParticipantFromClient always uses —
        // no separate domain command for an inline-created client.
        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, bookingClient.CreateCount);
            Assert.Contains("Bohdan", cut.Markup);
        });

        // Removing the just-added row cancels the booking it created, same shape as removing a
        // picked-existing-client row (a same-session correction, fixed internal reason code).
        await cut.InvokeAsync(() => cut.Find(".fp-remove").Click());

        cut.WaitForAssertion(() =>
        {
            Assert.Single(bookingClient.Cancelled);
            Assert.Equal("host_added_in_error", bookingClient.Cancelled[0].ReasonCode);
            Assert.DoesNotContain("Bohdan", cut.Markup);
        });
    }

    // #13687 — the host adds somebody else, so the duplicate names that person and does not say «you are already booked».
    [Fact]
    public async Task AddParticipant_AlreadyBookedClient_IsNamed()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}").SetupVoid("bringIntoView", _ => true).SetVoidResult();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        var crmClient = new FakeCrmAdminClient();
        crmClient.ClientsByTenant[tenantId] = [new ClientDto(Guid.NewGuid(), "Ірина", "Коваль", "irina@example.com", null, "Active", GdprConsentGiven: true, IsErased: false)];
        Services.AddScoped<FlowOS.Web.CRM.ICrmAdminClient>(_ => crmClient);
        Services.AddScoped<FlowOS.Web.Booking.IBookingAdminClient>(_ => new FakeBookingAdminClient { Refusal = "booking.duplicate_active_booking" });

        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        await PressAddBookingAsync(cut);
        var picker = cut.WaitForElement(".flow-client-picker");
        await cut.InvokeAsync(() => picker.QuerySelector("button")!.Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".flow-client-picker .fep-result-btn")));
        var pick = cut.Find(".flow-client-picker .fep-result-btn");
        await cut.InvokeAsync(() => pick.Click());

        cut.WaitForAssertion(() => Assert.Contains("Ірина Коваль is already booked for this class.", cut.Markup));
    }

    [Fact]
    public async Task TheLeadersAdd_NamesWhoAlreadyHoldsABooking()
    {
        var olena = Own("Олена Коваль");
        var fake = new FakeLeaderAddClient(students: [olena])
        {
            StudentLines = [new FlowOS.Web.Booking.LeaderAddLine(olena.ActorId, olena.Name, false, AlreadyBooked: true, ErrorCode: "booking.duplicate_active_booking")],
        };
        var (_, _, cut) = RenderAsLeader(fake);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.eov-add")));
        cut.Find("button.eov-add").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".la-pick")));
        cut.Find(".la-pick").Click();
        cut.WaitForAssertion(() => Assert.True(dock.AllKeys().First(k => k.Label == "Add 1").Enabled));
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Add 1").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("Олена Коваль is already booked for this class.", cut.Markup));
        Assert.DoesNotContain("You already have", cut.Markup);
    }

    private sealed class FakeCrmAdminClient : FlowOS.Web.CRM.ICrmAdminClient
    {
        public Task<FlowOS.Modules.CRM.Application.Queries.MergeCandidates> GetMergeCandidatesAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid startedFrom, string? searchTerm, CancellationToken cancellationToken) => Task.FromResult(FlowOS.Modules.CRM.Application.Queries.MergeCandidates.None);
        public Task<FlowOS.Modules.CRM.Application.Queries.ClientDto> MergeClientsAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid survivorId, Guid retiredId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Dictionary<Guid, IReadOnlyList<ClientDto>> ClientsByTenant { get; } = [];

        public Task<FlowOS.BuildingBlocks.Application.Pagination.PagedResult<ClientDto>> SearchClientsAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
        {
            ClientsByTenant.TryGetValue(tenantId.Value, out var clients);
            clients ??= [];
            return Task.FromResult(new FlowOS.BuildingBlocks.Application.Pagination.PagedResult<ClientDto>(clients, clients.Count, page, pageSize));
        }

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ClientDto>>([]);
        public Task<ClientDto?> GetClientAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.CRM.ClientCardModel?> GetClientCardAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        // #6245 — inline create-new-person calls this from the add-participant step's picker.
        public Task<ClientDto> CreateClientAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken)
            => Task.FromResult(new ClientDto(
                Guid.NewGuid(), firstName, lastName, email, phone, "Active",
                GdprConsentGiven: true, IsErased: false));
        public Task<ClientDto> CreateAnonymousVisitorAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, string? displayLabel, CancellationToken cancellationToken)
            => Task.FromResult(new ClientDto(
                Guid.NewGuid(), displayLabel ?? "Гість", string.Empty, null, null, "Active",
                GdprConsentGiven: false, IsErased: false));
        public Task<ClientDto> UpdateClientAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> InactivateClientAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> ReactivateClientAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> SetClientNoteAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<string> InviteClientAsStudentAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto?> GetClientByActorAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(null);
        public Task<IReadOnlyList<(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId, Guid, string)>>([]);
    }

    private sealed class FakeBookingAdminClient : FlowOS.Web.Booking.IBookingAdminClient
    {
        // #6245 — tracked so the inline-create add/remove test can assert on the exact call, not just
        // that the step didn't throw. Additive: every existing test still gets the same happy-path
        // returns as before.
        public string? Refusal { get; set; }
        public int CreateCount { get; private set; }
        public List<(Guid BookingId, string ReasonCode)> Cancelled { get; } = [];

        public Task<IReadOnlyList<FlowOS.Web.Booking.TenantBookingView>> GetInWindowAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Booking.TenantBookingView>>([]);
        public Task<IReadOnlyList<FlowOS.Web.Booking.TenantBookingView>> GetForTeacherInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Booking.TenantBookingView>>([]);

        public Task<FlowOS.Web.Booking.VenuelessCancelEligibility> GetVenuelessCancelEligibilityAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task CancelVenuelessBookingAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid bookingId, Guid slotId, string reasonCode, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.Booking.Application.Queries.BookingDto> CancelBookingWithReasonAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid bookingId, string reasonCode, CancellationToken cancellationToken)
        {
            Cancelled.Add((bookingId, reasonCode));
            return Task.FromResult(new FlowOS.Modules.Booking.Application.Queries.BookingDto(bookingId, FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client, Guid.NewGuid(), Guid.NewGuid(), "Cancelled", DateTimeOffset.UtcNow, null, DateTimeOffset.UtcNow, reasonCode));
        }

        public Task<TimeSpan> GetCancellationWindowAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(TimeSpan.FromHours(24));

        public Task<FlowOS.BuildingBlocks.Application.Pagination.PagedResult<FlowOS.Modules.Booking.Application.Queries.BookingDto>> GetClientBookingsAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Booking.Application.Queries.BookingDto> CreateBookingAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid clientId, Guid slotId, int slotCapacity, CancellationToken cancellationToken)
        {
            if (Refusal is { } code)
                throw new InvalidOperationException(code);

            CreateCount++;
            return Task.FromResult(new FlowOS.Modules.Booking.Application.Queries.BookingDto(Guid.NewGuid(), FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client, clientId, slotId, "Confirmed", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null));
        }

        public Task<FlowOS.Modules.Scheduling.Application.Queries.ClassAvailabilityDto?> GetSlotAvailabilityAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Modules.Scheduling.Application.Queries.ClassAvailabilityDto?>(null);

        public Task<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingDto>> GetSlotBookingsAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingDto>>([]);
    }

    // ── #6767 — an individual session has ONE seat ───────────────────────────────────────────────
    // The fill row is «Учасник»: «Вільно» / «Зайнято» (the participant's NAME only for the audience that already
    // sees the sign-up list), never dots or «N з M»; a taken seat offers no waitlist, and no booking, key.
    // Asserted in Ukrainian — the surface's own language — and each against the group control above/below it.

    private static void InUkrainian(Action body)
    {
        var previous = (System.Globalization.CultureInfo.CurrentCulture, System.Globalization.CultureInfo.CurrentUICulture);
        var uk = new System.Globalization.CultureInfo("uk");
        System.Globalization.CultureInfo.CurrentCulture = uk;
        System.Globalization.CultureInfo.CurrentUICulture = uk;
        try
        {
            body();
        }
        finally
        {
            (System.Globalization.CultureInfo.CurrentCulture, System.Globalization.CultureInfo.CurrentUICulture) = previous;
        }
    }

    private static string Flat2(string text) => text.Replace("\u00A0", " ").Trim();

    private static string Flat(string text) => text.Replace("\u00A0", " ").Replace("₴", "").Replace(",00", "").Replace("  ", " ").Trim();

    private static string ParticipantRowValue(AngleSharp.Dom.IElement row)
        => row.QuerySelector(".fef-fill")!.TextContent.Trim();

    [Fact]
    public void IndividualSession_TakenSeat_SaysTaken_NoDots_AndOffersNeitherWaitlistNorBook()
    {
        InUkrainian(() =>
        {
            var id = Guid.NewGuid();
            UseClient(new EventDetailViewModel(id, "Практика 1:1", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 1, 1, "BookingOpen", null, null, EventType: "Individual"));

            var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

            var dock = Services.GetRequiredService<ShellDockState>();
            cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
            Assert.Equal("Місце зайняте", cut.Find("[data-testid=esv-seat-taken] .esv-row-name").TextContent.Trim());
            Assert.Empty(cut.FindAll("[data-testid=esv-price]"));
            Assert.DoesNotContain(dock.AllKeys(), k => k.Label is "Стати в чергу" or "Записатися");
        });
    }

    [Fact]
    public void IndividualSession_FreeSeat_SaysFree_AndStillOffersBook()
    {
        InUkrainian(() =>
        {
            var id = Guid.NewGuid();
            UseClient(new EventDetailViewModel(id, "Практика 1:1", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 1, 0, "BookingOpen", null, null, EventType: "Individual"));

            var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

            var dock = Services.GetRequiredService<ShellDockState>();
            cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
            Assert.Empty(cut.FindAll("[data-testid=esv-seat-taken]"));
            Assert.Empty(cut.FindAll("[data-testid=esv-seats]"));
            Assert.Contains(dock.AllKeys(), k => k.Label == "Записатися");
        });
    }

    // #8762 layer 9 (board EventQueue, D15-W5): a viewer who already waits for a full class is offered the way OUT, not the join they have already made.
    [Fact]
    public void AFullClass_TheViewerAlreadyWaitsFor_OffersToLeaveTheQueue_NotToJoinIt()
    {
        InUkrainian(() =>
        {
            var id = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            UseClient(
                new EventDetailViewModel(id, "Вечірня Yin", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Марія", null, 1, 1, "BookingOpen", null, null),
                myQueueEntry: new FlowOS.Web.Booking.StudentQueuedEntryDto(Guid.NewGuid(), tenantId, "My Studio", id, "Вечірня Yin", Upcoming, Upcoming.AddHours(1), 2));
            JSInterop.Setup<string>("flowosPushPermission").SetResult("default");

            var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
                .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
                .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

            var dock = Services.GetRequiredService<ShellDockState>();
            cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
            Assert.Contains(dock.AllKeys(), k => k.Label == "Вийти з черги");
            Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Стати в чергу");
        });
    }

    // D52-R11: taking the exit shows the toast and drops the key at once, and the command has NOT gone while the toast lives; «Скасувати» gives the key back and never sends it.
    [Fact]
    public async Task LeavingTheQueue_HoldsItsCommandForTheToast_AndTheToastsCancelNeverSendsIt()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var entry = new FlowOS.Web.Booking.StudentQueuedEntryDto(Guid.NewGuid(), tenantId, "My Studio", id, "Вечірня Yin", Upcoming, Upcoming.AddHours(1), 2);
        UseClient(new EventDetailViewModel(id, "Вечірня Yin", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Марія", Guid.NewGuid(), 1, 1, "BookingOpen", "Світлий зал", 30000), myQueueEntry: entry);
        JSInterop.Setup<string>("flowosPushPermission").SetResult("default");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Leave the queue"));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Leave the queue").OnClick.InvokeAsync());

        var notices = Services.GetRequiredService<ShellNotices>();
        Assert.NotNull(notices.Toast);
        Assert.Empty(_fake!.LeftQueues);
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label is "Leave the queue" or "Join the waitlist");

        var toast = notices.Toast!;
        notices.DismissToast(toast, commit: false);
        await cut.InvokeAsync(() => toast.Undo!());

        Assert.Empty(_fake.LeftQueues);
        Assert.Contains(dock.AllKeys(), k => k.Label == "Leave the queue");
    }

    // A leave that fails must not leave the sheet without its key for good: when the held command ends in an error the sheet is read again, so the person sees they are still in the queue.
    [Fact]
    public async Task LeavingTheQueue_WhenTheCommandFails_GivesTheKeyBack()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var entry = new FlowOS.Web.Booking.StudentQueuedEntryDto(Guid.NewGuid(), tenantId, "My Studio", id, "Вечірня Yin", Upcoming, Upcoming.AddHours(1), 2);
        UseClient(new EventDetailViewModel(id, "Вечірня Yin", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Марія", Guid.NewGuid(), 1, 1, "BookingOpen", "Світлий зал", 30000), myQueueEntry: entry, leaveQueueThrows: true);
        JSInterop.Setup<string>("flowosPushPermission").SetResult("default");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Leave the queue"));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Leave the queue").OnClick.InvokeAsync());
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Leave the queue");

        Services.GetRequiredService<ShellNotices>().DismissToast();

        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Leave the queue"));
    }

    // The control for the two above: the SAME one-seat numbers on a GROUP class keep the meter and the label.
    [Fact]
    public void GroupClass_WithOneSeat_OffersTheQueueKey()
    {
        InUkrainian(() =>
        {
            var id = Guid.NewGuid();
            UseClient(new EventDetailViewModel(id, "Вечірня Yin", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Марія", null, 1, 1, "BookingOpen", null, null));

            var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

            var dock = Services.GetRequiredService<ShellDockState>();
            cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
            Assert.Contains(dock.AllKeys(), k => k.Label == "Стати в чергу");
        });
    }

    // Only the audience that already sees the sign-up list may read a name: an ordinary student viewing a taken
    // seat reads «Зайнято» even when a list is available to the fake — the gate, not the data, decides.
    [Fact]
    public void IndividualSession_AStudentViewing_DoesNotSeeTheParticipantsName()
    {
        InUkrainian(() =>
        {
            var id = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            UseClient(new EventDetailViewModel(id, "Практика 1:1", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 1, 1, "BookingOpen", null, null, EventType: "Individual"));
            UseSignUpsView(new FlowOS.Web.Scheduling.SignUpListView([Person("Марія Лис")], []));

            var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
                .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
                .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

            cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=esv-seat-taken]")));
            Assert.DoesNotContain("Марія Лис", cut.Markup);
        });
    }

    [Fact]
    public void Full_PutsWaitlistKeyOnDock_NotBook()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Вечірня Yin", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Марія", null, 6, 6, "BookingOpen", null, null));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Join the waitlist");
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Book");
    }


    [Fact]
    public void PayChoice_WithAMembership_IsAOneLineFact_NotARadio()
    {
        // #3172 — a membership covers the class, so it is the only option: drawn as a FACT, not a control.
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, null),
            hasMembership: true);

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Equal("Covered by your membership", cut.Find(".ev-pay-fact").TextContent.Trim());
        Assert.Empty(cut.FindAll(".ev-pay input"));
        Assert.DoesNotContain("Pay now", cut.Markup);
        Assert.Contains(dock.AllKeys(), k => k.Label == "Book");
    }

    // #6815 — a membership that excludes this individual session is not offered; the body says why, above the
    // ordinary pay choice, and a free class (nothing to cover) stays silent.
    [Theory]
    [InlineData(true, 25000L, true)]
    [InlineData(false, 25000L, false)]
    [InlineData(true, null, false)]
    public void MembershipNotCovering_NoteShowsOnlyForAPricedClass_WhenTheClientReportsIt(bool reported, long? price, bool expectNote)
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Індивідуальне", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 1, 0, "BookingOpen", null, price),
            membershipNotCovering: reported);

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Equal(expectNote, cut.Markup.Contains("doesn't cover individual sessions", StringComparison.Ordinal));
    }

    [Fact]
    public void MembershipNotCovering_StatesItInUkrainian_InsteadOfFailing()
    {
        InUkrainian(() =>
        {
            var id = Guid.NewGuid();
            UseClient(new EventDetailViewModel(id, "Індивідуальне", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 1, 0, "BookingOpen", null, 25000L),
                membershipNotCovering: true);

            var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
                .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
                .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

            var dock = Services.GetRequiredService<ShellDockState>();
            cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
            Assert.Contains("Ваш абонемент не покриває індивідуальні заняття", cut.Markup, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task FreeClassWithNoMembership_BooksDirectly_WithoutAnEmptyPayTimingStep()
    {
        // #3176 — a free class (null price) and no membership has nothing to choose: the booking step would
        // be an empty picker with no confirmable option. Instead the Book key books directly — no step
        // opens, and RegisterAsync is called.
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Пробний клас", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, null),
            hasMembership: false);
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book").OnClick.InvokeAsync());

        // No pay-timing step opened, and the booking went through directly.
        cut.WaitForAssertion(() => Assert.True(client.Registered));
        Assert.DoesNotContain("ev-step", cut.Markup);
        Assert.DoesNotContain("Visit from membership", cut.Markup);
        Assert.DoesNotContain("Pay now", cut.Markup);
    }

    // D52-V2 (#11042, boards DetailContactLine / DetailContactPhone): the line under the class, and the optional phone field saved BEFORE the booking.
    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, FakeEventDetailClient Client, FlowOS.Web.Student.IBookingContactClient Contact) RenderBookingWithContact(BookingPhoneSaveStub save)
    {
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Пробний клас", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, null),
            hasMembership: false);
        var contact = NSubstitute.Substitute.For<FlowOS.Web.Student.IBookingContactClient>();
        contact.GetAsync(Arg.Any<PlatformActorId>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new FlowOS.Web.Student.BookingContactLine(true, "My Studio", "Олена", AskPhone: true)));
        contact.SavePhoneAsync(Arg.Any<PlatformActorId>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(save.Result));
        Services.AddSingleton(contact);
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        return (cut, client, contact);
    }

    private sealed record BookingPhoneSaveStub(FlowOS.Web.Student.BookingPhoneSave Result);

    [Fact]
    public async Task ATypedContactPhone_IsSavedToTheAccountBeforeTheBooking_AndTheLineNamesTheSpaceAndTheTeacher()
    {
        var (cut, client, contact) = RenderBookingWithContact(new BookingPhoneSaveStub(FlowOS.Web.Student.BookingPhoneSave.Saved));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        cut.WaitForAssertion(() => Assert.Contains("will see your phone", cut.Find("[data-testid=esv-contact]").TextContent));
        Assert.Contains("My Studio", cut.Find("[data-testid=esv-contact]").TextContent);
        Assert.Contains("Олена", cut.Find("[data-testid=esv-contact]").TextContent);

        cut.Find("#esv-contact-phone-input").Input("+380501112233");
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(client.Registered));
        await contact.Received(1).SavePhoneAsync(Arg.Any<PlatformActorId>(), "+380501112233", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ANumberThatBelongsToAnotherAccount_StopsTheBooking_AndIsSaidOnTheField()
    {
        var (cut, client, contact) = RenderBookingWithContact(new BookingPhoneSaveStub(FlowOS.Web.Student.BookingPhoneSave.Taken));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("#esv-contact-phone-input")));

        cut.Find("#esv-contact-phone-input").Input("+380501112233");
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("belongs to another account", cut.Find("[data-testid=esv-contact-phone-error]").TextContent));
        Assert.False(client.Registered);
    }

    [Fact]
    public async Task AnEmptyContactPhoneField_DoesNotStopTheBooking_AndSavesNothing()
    {
        var (cut, client, contact) = RenderBookingWithContact(new BookingPhoneSaveStub(FlowOS.Web.Student.BookingPhoneSave.Saved));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("#esv-contact-phone-input")));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(client.Registered));
        await contact.DidNotReceive().SavePhoneAsync(Arg.Any<PlatformActorId>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // #5569 — the step must not ask a question this studio cannot answer. Under a `Required` policy prepay
    // is the studio's rule, not the student's choice, so «Оплатити пізніше» is not on offer.
    [Fact]
    public void UnderRequiredPolicy_PrepayIsAFact_AndTheDockSaysBookAndPay()
    {
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000))
        {
            PayFlow = BookingPayFlow.OnlineRequired,
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        // One option is a fact, not a radio; «після» is not offered, and the «no payment needed» hint is never shown.
        Assert.Equal("Pay online", cut.Find(".ev-pay-fact").TextContent.Trim());
        Assert.Empty(cut.FindAll(".ev-pay input"));
        Assert.DoesNotContain("Pay after", cut.Markup);
        Assert.DoesNotContain("Booking requires no payment", cut.Markup);
        Assert.Contains(dock.AllKeys(), k => k.Label == "Book" && k.Kind == DockKeyKind.Primary);
    }

    // The other end of the same rule: a studio with no online route has nothing to charge with, so
    // «Оплатити зараз» — an answer nothing could honour — is not offered. «Оплатити пізніше» still is,
    // because it is not an empty choice: it is what actually happens, and it keeps the CONFIRM step.
    //
    // That second half is the point. `PaymentTimingPolicy.Off` is the DEFAULT, so collapsing this case to
    // an empty option set would hand #3176's direct-book shortcut to every priced class in every studio
    // that has simply never configured payment timing: a 250 UAH class booked on one tap, debt and all,
    // with nothing to confirm. #3176's shortcut was scoped to a FREE class, where nothing is at stake.
    [Fact]
    public void WithNoOnlineRoute_ThePricedClassStatesPayAtTheStudio_AndStillAsksToConfirm()
    {
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000))
        {
            PayFlow = BookingPayFlow.StudioOnly,
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        Assert.Equal("pay on the spot", cut.Find("[data-testid=esv-pay-onsite]").TextContent.Trim());
        Assert.Empty(cut.FindAll(".ev-pay-fact"));   // said once, in the price row (D52-X24)
        Assert.DoesNotContain("Pay now", cut.Markup);
        Assert.Contains(dock.AllKeys(), k => k.Label == "Book");
        // Showing the fact books nothing — the tap on the dock key is what does, and it stays a tap.
        Assert.False(client.Registered);
    }

    // #5569 — a claimed FREE trial owes nothing, so an OnlineRequired studio must not demand «Оплатити
    // зараз» from a newcomer the server is about to book for free. RegisterAsync exempts the trial before
    // it decides whether a checkout is owed; the step has to make the same exemption, or it asks for a
    // payment that is never taken.
    [Fact]
    public void AFreeTrialUnderRequiredPolicy_IsNotAskedToPayNow()
    {
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            trialEligible: true)
        {
            PayFlow = BookingPayFlow.OnlineRequired,
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        Assert.Equal("Trial class", cut.Find(".ev-pay-fact").TextContent.Trim());
        Assert.DoesNotContain("Pay now", cut.Markup);
        Assert.Contains(dock.AllKeys(), k => k.Label == "Book");
    }

    // #5569 — and the choice, once made, is acted on. «Оплатити зараз» under an Optional policy books the
    // seat and lands in the pay step with a real checkout, instead of stopping at «успішно записано» and
    // leaving the student to find the «Оплатити» dock key on some later visit.
    [Fact]
    public async Task PayNow_BooksAndOpensThePayStep_WithTheSuccessNoticeKept()
    {
        var question = AfterBookingQuestionTests.AsksAboutTheTeacher();
        Services.AddSingleton(question);
        var id = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000))
        {
            PayFlow = BookingPayFlow.Choice,
            RegisterResult = RegisterOutcome.BookedPaymentDue,
            // No booking before the click — otherwise the dock offers «Скасувати», not «Записатися» —
            // and this one the moment RegisterAsync succeeds, which is what OpenPayFromDock needs.
            BookingIdAfterRegister = bookingId,
            PaymentState = new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: true, HasOutstandingDebt: true),
            Checkout = new OnlineCheckoutResult(
                FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.Monobank,
                PaymentId: Guid.NewGuid(),
                LiqPayData: null, LiqPaySignature: null, MonobankRedirectUrl: "https://pay.mbnk.test/invoice"),
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        // Owner review 2026-09-30 — «Оплатити зараз» is on screen and already selected, so ONE tap on the dock
        // key books with it (it used to be: open a step, pick, tap the dock again).
        Assert.True(cut.FindAll(".ev-pay-opt").First(b => b.TextContent.Contains("Pay now")).QuerySelector("input")!.HasAttribute("checked"));
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book" && k.Enabled).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(client.PaymentInitiated));
        Assert.Equal(BookingPayTiming.PayNow, client.RegisteredTiming);
        // The checkout affordance is on screen…
        cut.WaitForAssertion(() => Assert.Contains("https://pay.mbnk.test/invoice", cut.Markup));
        // …and the half of the answer that says the seat is held has not been swept away with it: it is
        // now the pay step's ONE line (#6655), not a notice and a banner beside it.
        Assert.Contains("Spot reserved. Pay", cut.Markup);
        // #13771 — the question stands on the way back from the checkout, so it is not put (and not spent) on the way to it.
        Assert.Empty(cut.FindAll("[data-block=after-booking]"));
        await question.DidNotReceiveWithAnyArgs().RememberAskedAsync(default!, default!, default);
    }

    // #13771 — the checkout could not be opened: the person stays here, booked, and is asked.
    [Fact]
    public async Task PayNow_WhenTheCheckoutIsRefused_AsksHere()
    {
        Services.AddSingleton(AfterBookingQuestionTests.AsksAboutTheTeacher());
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000))
        {
            PayFlow = BookingPayFlow.Choice,
            RegisterResult = RegisterOutcome.BookedPaymentDue,
            BookingIdAfterRegister = Guid.NewGuid(),
            PaymentState = new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: true, HasOutstandingDebt: true),
            CheckoutRefusal = "payment.provider_not_connected",
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book" && k.Enabled).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-block=after-booking]")));
    }

    // #13771 — back from the checkout the booking opened (D52-X109 (4)).
    [Fact]
    public void BackFromTheCheckout_TheQuestionIsPut()
    {
        Services.AddSingleton(AfterBookingQuestionTests.AsksAboutTheTeacher());
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid());
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo($"/me/feed?event={id}&booked=1");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-block=after-booking]")));
    }

    // #11046 — «Оплатити зараз» in a space with BOTH online acquirers connected: the booking lands on the choice (monobank / LiqPay), not straight in one hosted checkout, and the picked one is what opens.
    [Fact]
    public async Task PayNow_WithTwoConnectedAcquirers_OpensTheChoiceFirst_AndTheChosenOneOpens()
    {
        var id = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000))
        {
            PayFlow = BookingPayFlow.Choice,
            RegisterResult = RegisterOutcome.BookedPaymentDue,
            BookingIdAfterRegister = bookingId,
            PaymentState = new BookingPaymentState(
                BookingPayFlow.Choice, 25000, CanPay: true, HasOutstandingDebt: true,
                OnlineProviders: [FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.Monobank, FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.LiqPay]),
            Checkout = FlowOS.Modules.Payments.Application.Commands.OnlineCheckoutResult.FromLiqPay(
                new FlowOS.Modules.Payments.Application.Commands.LiqPayCheckoutResult("encoded-data", "sig", bookingId)),
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book" && k.Enabled).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".pw-way").Count));
        Assert.False(client.PaymentInitiated);

        cut.FindAll(".pw-way")[1].Click();
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label.StartsWith(PayKeyLabel + " ", StringComparison.Ordinal)).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(client.PaymentInitiated));
        Assert.Equal(FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.LiqPay, client.ChosenProvider);
    }

    // #11046, board DeskPay («× / Esc go back to the class»): while the choice of how to pay is open, the host's ✕ and Esc ask the detail to step back first. Measured on staging 2026-11-23, build 95ba0a472: the ✕ closed the
    // whole panel and left the feed. True means the choice was open and the class is back; asked again, with nothing to step back from, it answers false and the host closes the panel as before.
    [Fact]
    public async Task PayChoice_StepBackFromIt_ReturnsToTheClass_AndAnswersFalseWhenThereIsNothingToStepBackFrom()
    {
        // #13771 — the question waits while the choice is open, and is put when it is left without a payment.
        Services.AddSingleton(AfterBookingQuestionTests.AsksAboutTheTeacher());
        var id = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000))
        {
            PayFlow = BookingPayFlow.Choice,
            RegisterResult = RegisterOutcome.BookedPaymentDue,
            BookingIdAfterRegister = bookingId,
            PaymentState = new BookingPaymentState(
                BookingPayFlow.Choice, 25000, CanPay: true, HasOutstandingDebt: true,
                OnlineProviders: [FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.Monobank, FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.LiqPay]),
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        var detail = cut.FindComponent<EventDetail>().Instance;

        Assert.False(await cut.InvokeAsync(() => detail.StepBackFromPayChoiceAsync()));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book" && k.Enabled).OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".pw-way").Count));
        Assert.Empty(cut.FindAll("[data-block=after-booking]"));

        Assert.True(await cut.InvokeAsync(() => detail.StepBackFromPayChoiceAsync()));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".pw-way")));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-block=after-booking]")));
        Assert.False(await cut.InvokeAsync(() => detail.StepBackFromPayChoiceAsync()));
    }

    // #11747 — the sheet of a booked class whose order is not provisioned on the first read: the fake answers «not provisioned» once and then the real state.
    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, FakeEventDetailClient Client, ShellDockState Dock) RenderSheetToBook(RegisterOutcome outcome = RegisterOutcome.Booked)
    {
        EventDetail.OrderPollInterval = TimeSpan.FromMilliseconds(1);
        var id = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        stepScroll.SetupVoid("activate", _ => true).SetVoidResult();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000))
        {
            PayFlow = BookingPayFlow.Choice,
            RegisterResult = outcome,
            BookingIdAfterRegister = bookingId,
            PaymentState = new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: true, HasOutstandingDebt: true),
        };
        client.PaymentStateReads.Enqueue(new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: true, HasOutstandingDebt: false));
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        return (cut, client, dock);
    }

    // #11747 — the booking's order is not provisioned when the sheet reloads right after the booking (the worker holds the row): the sheet reads again and the pay key is there, no second opening needed.
    [Fact]
    public async Task RightAfterBooking_WhenTheOrderIsNotProvisionedYet_TheSheetReadsAgain_AndOffersPay()
    {
        var (cut, client, dock) = RenderSheetToBook();
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book" && k.Enabled).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == PayKeyLabel && k.Enabled));
        Assert.True(client.PaymentStateReadCount >= 2);
    }

    // Review of the PR: a sheet closed during the wait must not take the dock back and must stop reading.
    [Fact]
    public async Task ASheetClosedDuringTheWait_DoesNotTakeTheDockBack_AndStopsReading()
    {
        var (cut, client, dock) = RenderSheetToBook();
        var held = new TaskCompletionSource();
        var reached = new TaskCompletionSource();
        client.OnPaymentStateRead = number =>
        {
            if (number != 2)
                return Task.CompletedTask;

            reached.SetResult();
            return held.Task;
        };
        var booking = cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book" && k.Enabled).OnClick.InvokeAsync());
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(10));

        cut.Render(ps => ps.Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid())))).AddChildContent("<p>gone</p>"));
        held.SetResult();
        await booking;

        Assert.True(dock.Current?.Keys is null || !dock.AllKeys().Any(), "dock: " + string.Join(", ", dock.AllKeys().Select(k => k.Label)));
        Assert.Equal(2, client.PaymentStateReadCount);
    }

    // Review of the PR: a failed re-read ends the wait, never the circuit, and the booking stays booked.
    [Fact]
    public async Task AFailedReReadAfterTheBooking_EndsTheWait_AndDoesNotThrow()
    {
        var (cut, client, dock) = RenderSheetToBook();
        client.OnPaymentStateRead = number => number == 2 ? Task.FromException(new InvalidOperationException("transient")) : Task.CompletedTask;

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book" && k.Enabled).OnClick.InvokeAsync());

        Assert.Equal(2, client.PaymentStateReadCount);
        Assert.Contains(dock.AllKeys(), k => k.Label.StartsWith("Cancel", StringComparison.Ordinal));
    }

    // #6655 — on the pay step the dock offers «Оплатити», never the «Записатися» key for the thing just
    // done, and the body says the fact once instead of banner + notice + hint.
    [Fact]
    public async Task PayStep_DockOffersPay_NotBook_AndBodySaysItOnce()
    {
        var id = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        stepScroll.SetupVoid("activate", _ => true).SetVoidResult();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000))
        {
            PayFlow = BookingPayFlow.Choice,
            RegisterResult = RegisterOutcome.BookedPaymentDue,
            BookingIdAfterRegister = bookingId,
            PaymentState = new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: true, HasOutstandingDebt: true),
            Checkout = FlowOS.Modules.Payments.Application.Commands.OnlineCheckoutResult.FromLiqPay(
                new FlowOS.Modules.Payments.Application.Commands.LiqPayCheckoutResult("encoded-data", "sig", bookingId)),
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book" && k.Enabled).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("encoded-data", cut.Markup));
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == PayKeyLabel && k.Enabled));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label is "Book" or "Book");
        Assert.Equal(DockKeyKind.Primary, dock.AllKeys().Single(k => k.Label == PayKeyLabel).Kind);

        Assert.Single(cut.FindAll(".ev-step-hint"));
        Assert.Empty(cut.FindAll(".ev-banner"));
        Assert.Empty(cut.FindAll(".ev-notice"));
        Assert.DoesNotContain("you're booked", cut.Markup);
        Assert.DoesNotContain("to complete this booking", cut.Markup);

        // The key presses the body's own control — it starts no checkout of its own.
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == PayKeyLabel).OnClick.InvokeAsync());
        Assert.Single(stepScroll.Invocations, i => i.Identifier == "activate");
    }

    // #6655 — nothing owed, no «Оплатити»: a free class keeps «Записатися» on the dock, and the pay key never appears.
    [Fact]
    public void FreeClass_DockOffersBookOnly_NoPayKey()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        Assert.Contains(dock.AllKeys(), k => k.Label == "Book");
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == PayKeyLabel);
    }

    [Fact]
    public async Task NoDetailSheetOpensASheet_TheNestedSurfacesAreGone()
    {
        // Guards the defect itself (#2494): booking and cancel used to render .ev-scrim/.ev-sheet INSIDE
        // FlowMasterDetail's detail pane — a new stacking context (position:fixed; z-index:1) — so their
        // z-index:41 was re-based and the surface landed UNDER the nav-dock: visible, dimmed, unreachable.
        // Unit tests could not see that (they assert markup, not layout); what they CAN guard is the cause
        // — that no nested sheet is rendered at all. If either class returns, so does the bug.
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book").OnClick.InvokeAsync());

        Assert.Empty(cut.FindAll(".ev-scrim"));
        Assert.Empty(cut.FindAll(".ev-sheet"));
        Assert.DoesNotContain("role=\"dialog\"", cut.Markup);
    }
    [Fact]
    public void Price_Paid_RendersPublicPriceAmount()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000, EventType: "Individual"));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".esv")));

        Assert.NotEmpty(cut.FindAll("[data-testid=esv-price]"));
        // #5803 — PublicPriceDisplay ("250 ₴"), not Money.ToDisplay's internal "250.00 UAH": this price
        // is the same one the public class card and booking page show for the same slot.
        Assert.Contains("250\u00A0₴", cut.Find("[data-testid=esv-price]").TextContent);
        Assert.DoesNotContain("UAH", cut.Markup);
        Assert.DoesNotContain("Free", cut.Find("[data-testid=esv-price]").TextContent);
    }

    [Fact]
    public void Price_Zero_RendersFree()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Пробний клас", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 10, 0, "BookingOpen", null, 0, EventType: "Individual"));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".esv")));

        Assert.Equal("0 ₴", Flat2(cut.Find("[data-testid=esv-price]").TextContent));   // the sheet draws a free class as «0 ₴»
    }

    [Fact]
    public void Price_Null_RendersNoPriceRow()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        Assert.DoesNotContain("ev-row--price", cut.Markup);
    }

    // #3259 — the free-trial badge shows on a PRICED class for an eligible newcomer, and is absent for a
    // viewer who is not eligible (a returning student, or policy off).
    [Fact]
    public void TrialBadge_EligibleNewcomer_PricedClass_RendersBadge()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000, EventType: "Individual"), trialEligible: true);

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.Contains("First class", cut.Find("[data-testid=esv-price]").TextContent));
    }

    [Fact]
    public void TrialBadge_NotEligible_RendersNoBadge()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000, EventType: "Individual"), trialEligible: false);

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=esv-price]")));
        Assert.DoesNotContain("First class", cut.Find("[data-testid=esv-price]").TextContent);
    }

    // #5893 — the price row shows the price the viewer will pay, not the list price the pay step then contradicts.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderTrialPrice(
        long listKopecks, long? trialPrice = null, BookingPaymentState? paymentState = null, Guid? myBooking = null,
        bool eligible = true, bool ownTrial = false, bool discounted = true, bool past = false, bool membership = false)
    {
        var id = Guid.NewGuid();
        UseClient(
            new EventDetailViewModel(id, "Ранкова Hatha", past ? Start : Upcoming, (past ? Start : Upcoming).AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, listKopecks, EventType: "Individual"),
            myBooking: myBooking, hasMembership: membership, trialEligible: eligible, myBookingIsTrial: ownTrial, trialIsDiscounted: discounted,
            trialDiscountedPriceKopecks: trialPrice, paymentState: paymentState);
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
    }

    [Fact]
    public void Price_EligibleNewcomerDiscountedTrial_ShowsTrialPriceWithListPriceStruck()
    {
        var cut = RenderTrialPrice(50000, trialPrice: 30000);

        // The student sheet names the first class and then the list price (board EventStudent): «First class — 300, then 500».
        cut.WaitForAssertion(() => Assert.StartsWith("First class — 300", Flat(cut.Find("[data-testid=esv-price]").TextContent)));
        Assert.EndsWith("then 500", Flat(cut.Find("[data-testid=esv-price]").TextContent));
    }

    // #13818 (DEC-455) — the viewer's discount is the price; the first class and a membership visit take none.
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void Price_WithADiscountOfTheViewer(bool firstClass, bool membership, bool shown)
    {
        _coupon = new FlowOS.Web.Booking.CouponOffer(10, 45_000);
        var cut = RenderTrialPrice(50000, eligible: firstClass, discounted: false, membership: membership);

        cut.WaitForAssertion(() => Assert.Contains("500", cut.Find("[data-testid=esv-price]").TextContent));
        Assert.Equal(shown, cut.Find("[data-testid=esv-price]").TextContent.Contains("with your 10% discount", StringComparison.Ordinal));
    }

    [Fact]
    public void Price_FreeModeTrial_KeepsListPrice()
    {
        var cut = RenderTrialPrice(50000, discounted: false);

        cut.WaitForAssertion(() => Assert.Contains("500", cut.Find("[data-testid=esv-price]").TextContent));
    }

    [Fact]
    public void Price_ReturningStudent_KeepsListPriceAndNoBadge()
    {
        var cut = RenderTrialPrice(50000, trialPrice: 30000, eligible: false);

        cut.WaitForAssertion(() => Assert.Contains("500", cut.Find("[data-testid=esv-price]").TextContent));
        Assert.DoesNotContain("First class", cut.Find("[data-testid=esv-price]").TextContent);
    }

    // #5000 — a studio running a Discounted-mode trial policy must see Detail.DiscountedTrialBadge, not the
    // Free wording BookingPage.razor would never show for the same policy.
    [Fact]
    public void TrialBadge_DiscountedModeOffer_RendersDiscountedWording()
    {
        var id = Guid.NewGuid();
        UseClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000, EventType: "Individual"),
            trialEligible: true, trialIsDiscounted: true, trialDiscountedPriceKopecks: 15000);

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.StartsWith("First class — 150", Flat(cut.Find("[data-testid=esv-price]").TextContent)));
        Assert.DoesNotContain("Free", cut.Find("[data-testid=esv-price]").TextContent);
    }

    // #2247 — a described slot renders the blurb paragraph; a slot with no description renders no ev-desc.
    [Fact]
    public void Description_Present_RendersBlurb()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null, "A gentle morning practice.", EventType: "Individual"));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".esv")));

        Assert.Contains("A gentle morning practice.", cut.Find(".esv-desc").TextContent);
    }

    [Fact]
    public void Description_Null_RendersNoBlurb()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        Assert.DoesNotContain("ev-desc", cut.Markup);
    }

    // ── The time-state line (#3081) ──────────────────────────────────────────
    //
    // #3067 withheld the booking keys on a begun class and its branch says "the sheet says why (below)".
    // There was no below: the status block rendered only «Ви записані» and «Ви проводите це заняття», so
    // a begun class fell through both and the keys vanished silently — the exact failure #2523's rule
    // exists to prevent. These assert the line EXISTS for a plain viewer, which is what no test asked.

    [Fact]
    public void TimeState_FinishedClass_SaysItHasEnded()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        Assert.Contains("The class has taken place", cut.Find("[data-testid=esv-state]").TextContent);   // D52-X76 — the eyebrow of the sheet of a class that is over
    }



    // #6692 — the time-state badge sits in the price-head badge column, under the discount badge.
    [Fact]
    public void TimeStateBadge_IsAbsent_ForAClassThatHasNotBegun()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio",
            Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, 35000));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        Assert.Empty(cut.FindAll(".ev-state"));
    }

    [Fact]
    public void TimeState_ClassInProgress_IsNotReportedAsFinished()
    {
        // The boundary is EndUtc, not the StartUtc the key-gates use. Telling a student mid-class that
        // the class is over is wrong, and it would contradict the «Провести заняття» key the same dock
        // offers the host from StartUtc onwards.
        var started = DateTimeOffset.UtcNow.AddMinutes(-30);
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", started, started.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        Assert.Contains("In progress", cut.Find("[data-testid=esv-state]").TextContent);   // D52-X76 — the eyebrow of the sheet of a class that has begun
        Assert.DoesNotContain("has taken place", cut.Markup);
    }

    [Fact]
    public void TimeState_UpcomingClass_SaysNothing()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        Assert.DoesNotContain("Class in progress", cut.Markup);
        Assert.DoesNotContain("Class has finished", cut.Markup);
    }

    // ── The booking-gate line (#3812) ────────────────────────────────────────
    //
    // RegisterAsync/JoinWaitlistAsync already asked Tenant.IsBookingOpen and refused correctly — but the
    // dock never asked it at all, so «Book» stayed on the dock, the tap failed, and the notice read the
    // same generic «Booking failed» as any other error. These assert the withheld key AND the gate line
    // that says why, the same "keys = the guards" law #3067's begun-class tests above already cover.

    [Fact]
    public void BookingGate_Closed_WithholdsTheBookKey_AndStatesTheOpeningDate()
    {
        var id = Guid.NewGuid();
        var opensAt = new DateTimeOffset(2026, 8, 28, 0, 0, 0, TimeSpan.Zero);
        UseClient(new EventDetailViewModel(
            id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null,
            IsBookingOpen: false, BookingOpensAtUtc: opensAt));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Book");
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Join the waitlist");
        // #11012: on the PAGE opened by a link there is nothing to swipe, so «Назад» stays in the dock and the line stays in the body — one passive line with the opening date, not a control.
        Assert.Single(cut.FindAll(".esv"));   // the positive half: the sheet WAS drawn, so the missing key is the gate's doing
        var gate = cut.Find("[data-testid=esv-gate]");
        Assert.Equal("Booking opens 28 August", gate.TextContent.Trim());
        Assert.Empty(gate.QuerySelectorAll("button, a"));
        Assert.Null(dock.Current!.Note);
        Assert.Equal(["Back"], dock.AllKeys().Select(k => k.Label).ToArray());
    }

    // #12812 (boards EventStudentOngoing / Past / Cancelled, D52-E2) — the read-only sheet has no key; the page opened by a link keeps «Назад».
    [Theory]
    [InlineData("BookingOpen", "ongoing", false, false)]
    [InlineData("BookingOpen", "ongoing", true, false)]
    [InlineData("BookingOpen", "past", false, false)]
    [InlineData("Cancelled", "ahead", false, false)]
    [InlineData("BookingOpen", "ongoing", false, true)]
    public void ClosedView_HasNoKeyInASheet_AndKeepsBackOnAPage(string status, string when, bool booked, bool asPage)
    {
        // Ongoing is a class begun long ago that has not ended yet, so no case reads the clock.
        var start = when == "ahead" ? Upcoming : StartedClass;
        var end = when == "past" ? StartedClass.AddHours(1) : Upcoming.AddHours(1);
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", start, end, "My Studio", Guid.Empty, "Олена", null, 8, 4, status, null, null), booked ? Guid.NewGuid() : null);

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, asPage)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=esv-state]")));
        cut.WaitForAssertion(() => Assert.Equal(asPage ? ["Back"] : [], dock.AllKeys().Select(k => k.Label).ToArray()));
    }

    // #13600 (board EventStudentBookedPast) — the booked person keeps «Написати» once the class has begun; whoever holds no booking has none.
    [Theory]
    [InlineData("ongoing", true)]
    [InlineData("past", true)]
    [InlineData("past", false)]
    public void ClosedView_OffersWrite_OnlyToTheBookedPerson(string when, bool booked)
    {
        var end = when == "past" ? StartedClass.AddHours(1) : Upcoming.AddHours(1);
        var id = Guid.NewGuid();
        var space = Guid.NewGuid();
        var model = new EventDetailViewModel(id, "Ранкова Hatha", StartedClass, end, "My Studio", space, "Олена", null, 8, 4, "BookingOpen", null, null) with { InstructorActorId = Guid.NewGuid() };
        UseClient(model, booked ? Guid.NewGuid() : null);

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id)));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=esv-state]")));
        cut.WaitForAssertion(() => Assert.Equal(
            booked ? [$"/me/messages/c/new?space={space}"] : [],
            cut.FindAll("[data-testid=esv-write]").Select(a => a.GetAttribute("href")).ToArray()));
    }

    // The same class as a SHEET (opened over the feed or the calendar): it closes by swipe or scrim, so the note stands alone where the keys were — no key at all, «Назад» included (D52-E2).
    [Fact]
    public void BookingGate_Closed_InASheet_LeavesTheNoteAsTheOnlyThingInTheDock()
    {
        var id = Guid.NewGuid();
        var opensAt = new DateTimeOffset(2026, 8, 28, 0, 0, 0, TimeSpan.Zero);
        UseClient(new EventDetailViewModel(
            id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null,
            IsBookingOpen: false, BookingOpensAtUtc: opensAt));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Equal("Booking opens 28 August", dock.Current!.Note);
        Assert.Empty(dock.AllKeys());
        Assert.Empty(cut.FindAll("[data-testid=esv-gate]"));   // the line is the dock's, not the body's, in a sheet
    }

    [Fact]
    public void BookingGate_Open_OffersTheBookKey_AndStatesNoGateLine()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(
            id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null,
            IsBookingOpen: true, BookingOpensAtUtc: null));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Book");
        Assert.DoesNotContain("The space opens", cut.Markup);
        Assert.Null(dock.Current!.Note);
        Assert.Empty(cut.FindAll("[data-testid=esv-gate]"));
    }

    // ── «Присутні» — a class that has happened (#6364) ──────────────────────────

    private sealed class FakePastClassClient(FlowOS.Web.Profile.PastClassDto? dto) : FlowOS.Web.Profile.IPastClassClient
    {
        public int Calls { get; private set; }

        public Task<FlowOS.Web.Profile.PastClassDto?> GetAsync(
            Guid slotId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId viewer, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(dto);
        }
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderEndedClass(
        FlowOS.Web.Profile.PastClassDto? past, DateTimeOffset? start = null)
    {
        var id = Guid.NewGuid();
        var begins = start ?? DateTimeOffset.UtcNow.AddHours(-48);
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", begins, begins.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, null), myBooking: start is null ? Guid.NewGuid() : null);   // a booked student of a class that has begun still reads the body with the past-class panel (layer 2 of #10828 moves it)
        _pastClient = new FakePastClassClient(past);
        Services.AddScoped<FlowOS.Web.Profile.IPastClassClient>(_ => _pastClient);
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
    }

    private FakePastClassClient? _pastClient;

    private string Unnamed() => Services
        .GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>()["Detail.UnnamedParticipant"].Value;

    [Fact]
    public void AClassThatHasNotEnded_NeverAsksForAttendance()
    {
        var cut = RenderEndedClass(new FlowOS.Web.Profile.PastClassDto(3, []), start: DateTimeOffset.UtcNow.AddHours(24));

        cut.WaitForElement(".esv");   // the class is still ahead: the student sheet, and no attendance read
        Assert.Equal(0, _pastClient!.Calls);
    }

    // ── «Хто записався» (#3111) ──────────────────────────────────────────────

    private void UseSignUps(params FlowOS.Web.Scheduling.SignUpEntry[] entries)
        => UseSignUpsView(new FlowOS.Web.Scheduling.SignUpListView(entries, []));

    // #12188 layer 6 (boards EventOwnerRosterError, EventDeskRosterError; D52-X69) — the space's editor whose roster read came back with nothing is drawn the owner view with one line and «Оновити»,
    // never a silently empty list, and never the paid sum or the queue as 0 (only the roster carries them).
    [Fact]
    public void AHostWhoseRosterDidNotLoad_IsDrawnTheFailedRosterState_AndRefreshAsksAgain()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 12, 9, "BookingOpen", null, null));
        var roster = new FakeClassRosterClient();
        Services.AddScoped<FlowOS.Web.Booking.IClassRosterClient>(_ => roster);
        ActivateHostFacet();

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=eov-roster-failed]")));
        Assert.Empty(cut.FindAll(".ev-signup-row, [data-testid=eov-row], [data-testid=eov-roster-empty]"));
        Assert.Equal("9 / 12", cut.Find("[data-testid=eov-failed-strip] .eov-num").TextContent.Trim());
        Assert.Single(cut.FindAll(".eov-cell"));
        var asked = roster.Calls;

        cut.Find("[data-testid=eov-roster-retry]").Click();

        cut.WaitForAssertion(() => Assert.True(roster.Calls > asked, "«Оновити» must read the roster again"));
    }

    [Fact]
    public void AHostWhoseRosterLoaded_IsNotDrawnTheFailedRosterState()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 12, 9, "BookingOpen", null, null));
        ActivateHostFacet();

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=eov-booked-num]")));
        Assert.Empty(cut.FindAll("[data-testid=eov-roster-failed], [data-testid=eov-failed-strip]"));
    }

    // A roster read that comes back with nothing. A draft and a cancelled class then keep the old body that draws their state (the owner view does not draw the space's draft or cancelled class yet).
    private void UseNoRoster() => Services.AddScoped<FlowOS.Web.Booking.IClassRosterClient>(_ => new FakeClassRosterClient());

    private FakeClassRosterClient? _signUpClient;

    // The roster the space's owner view draws (the fallback «Хто записався» list is gone, #12188 layer 6): the same people, as booked rows.
    private void UseSignUpsView(FlowOS.Web.Scheduling.SignUpListView? view)
    {
        var roster = view is null ? null : new FlowOS.Web.Booking.ClassRosterView(
            FlowOS.Web.Booking.ClassRosterRole.Space, 12, view.SignedUp.Count, view.Waitlisted.Count, 0, 0, 0, 0L,
            [.. view.SignedUp.Select(p => new FlowOS.Web.Booking.ClassRosterRow(p.BookingId ?? Guid.NewGuid(), p.ClientId, p.DisplayName, false, "Confirmed", null, FlowOS.Web.Components.Shared.BookingPaymentMark.None, null))],
            []);
        _signUpClient = new FakeClassRosterClient(roster);
        Services.AddScoped<FlowOS.Web.Booking.IClassRosterClient>(_ => _signUpClient);
    }

    private static FlowOS.Web.Scheduling.SignUpEntry Person(
        string name, string? phone = null, string? email = null, bool hasAccount = true, Guid? bookingId = null, string? source = null)
        => new(Guid.NewGuid(), name, phone, email, hasAccount, bookingId, Source: source);

    [Fact]
    public void SignUps_ANonHost_SeesNothing_AndTriggersNoLoad()
    {
        // #3111 / #3298 — the studio's contact list is the HOST's: a person who does not hold Host sees no rows and the query is not even fired.
        // D52-N1 / #9332: the question is «does this person hold Host and is the class of their tenant», no longer «is the Host facet active».
        Services.AddScoped<FlowOS.Web.Security.IClientPermissionCheck, ClaimsRolePermissionCheck>();
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        UseSignUps(Person("Олена Коваль"));
        var nonHost = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim("tenant_id", tenantId.ToString()),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(nonHost)))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Empty(cut.FindAll(".ev-signup-row"));
        Assert.Equal(0, _signUpClient!.Calls);
    }

    // ── D52-E10 (#9904) — the leader of a class in a space they do not host adds people from their own list or by phone.
    private static FlowOS.Web.Booking.LeaderAddStudent Own(string name, bool booked = false, int classes = 4) => new(Guid.NewGuid(), name, null, classes, new DateTimeOffset(2026, 4, 12, 9, 0, 0, TimeSpan.Zero), booked);

    private (Guid SlotId, FakeLeaderAddClient Fake, IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut) RenderAsLeader(FakeLeaderAddClient fake, bool asHostOfTheSpace = false)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var leader = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), "Простір Дихання", tenantId, "Олена", leader, 10, 7, "BookingOpen", null, null));
        UseSignUps(Person("Анна Мороз"));
        Services.AddScoped<FlowOS.Web.Booking.ILeaderAddClient>(_ => fake);
        JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}").SetupVoid("bringIntoView", _ => true).SetVoidResult();

        if (asHostOfTheSpace)
            ActivateHostFacet();
        var user = asHostOfTheSpace
            ? HostUser(leader, tenantId)
            : new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, leader.ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        return (id, fake, cut);
    }

    [Fact]
    public void TheLeaderOfAnotherSpacesClass_SeesTheAddKey_InTheSignUpsHeader()
    {
        var (_, fake, cut) = RenderAsLeader(new FakeLeaderAddClient(students: [Own("Олена Коваль")]));

        cut.WaitForAssertion(() => Assert.False(cut.Find("button.eov-add").HasAttribute("disabled")));
        Assert.True(fake.RefusalCalls >= 1);
        Assert.Empty(cut.FindAll("#ev-leader-add-reason"));
    }

    [Theory]
    [InlineData("leader_add.class_started", "The class has already started")]
    [InlineData("booking.class_is_full", "The class is full.")]
    [InlineData("leader_add.class_cancelled", "The class is cancelled")]
    public void WhenAddingIsImpossible_TheKeyStaysDisabled_AndSaysWhy(string code, string reason)
    {
        var (_, _, cut) = RenderAsLeader(new FakeLeaderAddClient(refusal: code));

        cut.WaitForAssertion(() => Assert.True(cut.Find("button.eov-add").HasAttribute("disabled")));
        Assert.Contains(reason, cut.Find("#ev-leader-add-reason").TextContent);
        Assert.Equal("ev-leader-add-reason", cut.Find("button.eov-add").GetAttribute("aria-describedby"));
    }

    [Fact]
    public void TheHostOfTheSpace_KeepsTheirOwnAddDoor_AndTheLeaderDoorIsNeverAsked()
    {
        var (_, fake, cut) = RenderAsLeader(new FakeLeaderAddClient(), asHostOfTheSpace: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.eov-add")));
        Assert.Equal(0, fake.RefusalCalls);
    }

    [Fact]
    public void AStudentWhoDoesNotLeadTheClass_IsOfferedNoLeaderKey_AndTheServerIsNotAsked()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Олена", Guid.NewGuid(), 10, 7, "BookingOpen", null, null));
        var fake = new FakeLeaderAddClient();
        Services.AddScoped<FlowOS.Web.Booking.ILeaderAddClient>(_ => fake);

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".esv")));
        Assert.Empty(cut.FindAll("button.eov-add"));
        Assert.Equal(0, fake.RefusalCalls);
    }

    [Fact]
    public async Task TheLeadersStep_ListsOnlyTheirOwnPeople_MarksTheBooked_AndTheDockBooksTheTicked()
    {
        var olena = Own("Олена Коваль");
        var daryna = Own("Дарина Савчук", classes: 12);
        var anna = Own("Анна Мороз", booked: true);
        var fake = new FakeLeaderAddClient(students: [olena, daryna, anna]);
        var (_, _, cut) = RenderAsLeader(fake);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.eov-add")));
        cut.Find("button.eov-add").Click();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".la-row").Count));

        // The board: the space's name in the foot, «записана» with no box for the booked, a count of seats.
        Assert.Contains("Простір Дихання", cut.Find(".la-foot").TextContent);
        Assert.Contains("You do not see the space's client base", cut.Find(".la-foot").TextContent);
        var bookedRow = cut.FindAll(".la-row").Single(r => r.TextContent.Contains("Анна Мороз"));
        Assert.Contains("booked", bookedRow.TextContent);
        Assert.Empty(bookedRow.QuerySelectorAll("button"));
        Assert.Equal("3 seats", cut.Find(".la-seats").TextContent);

        // Nothing ticked: the key says what it would do and is off.
        Assert.False(dock.AllKeys().First(k => k.Label.StartsWith("Add")).Enabled);

        cut.FindAll(".la-pick").Single(r => r.TextContent.Contains("Олена")).Click();
        cut.FindAll(".la-pick").Single(r => r.TextContent.Contains("Дарина")).Click();
        cut.WaitForAssertion(() => Assert.True(dock.AllKeys().First(k => k.Label == "Add 2").Enabled));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Add 2").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(2, fake.AddedStudents.Count));
        Assert.Equivalent(new[] { olena.ActorId, daryna.ActorId }, fake.AddedStudents);
        Assert.DoesNotContain(anna.ActorId, fake.AddedStudents);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".la")));
    }

    [Fact]
    public void TheLeadersSearch_NarrowsTheirOwnList_ByName()
    {
        var fake = new FakeLeaderAddClient(students: [Own("Олена Коваль"), Own("Дарина Савчук")]);
        var (_, _, cut) = RenderAsLeader(fake);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.eov-add")));
        cut.Find("button.eov-add").Click();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".la-row").Count));

        cut.Find(".la-search").Input("дар");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".la-row")));
        Assert.Contains("Дарина Савчук", cut.Find(".la-row").TextContent);
    }

    [Fact]
    public async Task ByPhone_TheDockBooksTheNameAndNumber_AndIsOffUntilBothAreGiven()
    {
        var fake = new FakeLeaderAddClient(students: [Own("Олена Коваль")]);
        var (_, _, cut) = RenderAsLeader(fake);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.eov-add")));
        cut.Find("button.eov-add").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".seg-item")));
        cut.FindAll(".seg-item")[1].Click();

        cut.WaitForAssertion(() => Assert.Equal("Add", dock.AllKeys().First(k => k.Label.StartsWith("Add")).Label));
        Assert.False(dock.AllKeys().First(k => k.Label == "Add").Enabled);
        Assert.Contains("already in the space", cut.Find(".la-hint").TextContent);

        cut.Find("input[name=la-name]").Change("Марта");
        cut.Find("input[name=la-phone]").Change("+380671234567");
        cut.WaitForAssertion(() => Assert.True(dock.AllKeys().First(k => k.Label == "Add").Enabled));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Add").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(("Марта", "+380671234567"), fake.AddedByPhone));
    }

    [Fact]
    public async Task ARefusalOfTheBooking_IsShownAsAReason_AndTheStepStaysOpen()
    {
        var olena = Own("Марта Ткач");
        var fake = new FakeLeaderAddClient(students: [olena]) { StudentLines = [new FlowOS.Web.Booking.LeaderAddLine(olena.ActorId, olena.Name, false, ErrorCode: "booking.class_is_full")] };
        var (_, _, cut) = RenderAsLeader(fake);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.eov-add")));
        cut.Find("button.eov-add").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".la-pick")));
        cut.Find(".la-pick").Click();
        cut.WaitForAssertion(() => Assert.True(dock.AllKeys().First(k => k.Label == "Add 1").Enabled));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Add 1").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("The class is full.", cut.Find(".la-failures").TextContent));
        Assert.NotEmpty(cut.FindAll(".la"));
    }

    [Fact]
    public void SignUps_AStudent_SeesNothing_AndTriggersNoLoad()
    {
        // #3298 DoD — an ordinary student is not the audience, so the list neither renders nor fires its
        // query. Calls == 0 is the load-gating half: auto-loading must not cost a query for viewers who
        // may not see it.
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", Guid.NewGuid(), 8, 4, "BookingOpen", null, null));
        UseSignUps(Person("Олена Коваль"));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Empty(cut.FindAll(".ev-signup-row"));
        Assert.Equal(0, _signUpClient!.Calls);
    }

    // ── #6223 — host transfer ────────────────────────────────────────────────

    private FakeTransferRescheduleClient? _rescheduleClient;

    private void UseTransfer(
        IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.AvailableSlotDto> candidates,
        IReadOnlyDictionary<Guid, FlowOS.Web.Booking.RescheduleOutcome>? outcomesByBookingId = null)
    {
        _rescheduleClient = new FakeTransferRescheduleClient(candidates, outcomesByBookingId);
        Services.AddScoped<FlowOS.Web.Booking.IRescheduleClient>(_ => _rescheduleClient);
    }

    // #6914 — «Перенести запис» is an action in the confirmed row's disclosure panel, not a dock key. Its gate is
    // the old key's gate, moved with it: host-only, future-only, and the row must be a confirmed booking.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderTransferHost(
        DateTimeOffset start, params FlowOS.Web.Scheduling.SignUpEntry[] signedUp)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", start, start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        UseSignUps(signedUp);
        UseTransfer([]);
        _transferSlotId = id;

        ActivateHostFacet();
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
    }

    private Guid _transferSlotId;

    [Fact]
    public void Transfer_NoDockKey_ExistsAnyMore()
    {
        var cut = RenderTransferHost(Upcoming, Person("Олена Коваль", bookingId: Guid.NewGuid()));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label.StartsWith("Transfer"));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Edit");
    }

    // A student sees no sign-up list at all, so there is no row to carry the action.
    [Fact]
    public void Transfer_RowAction_IsAbsent_ForAnOrdinaryStudent()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", Guid.NewGuid(), 8, 4, "BookingOpen", null, null));
        UseSignUps(Person("Олена Коваль", bookingId: Guid.NewGuid()));
        UseTransfer([]);

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Empty(cut.FindAll(".ev-signup-row--toggle"));
        Assert.DoesNotContain("Transfer booking", cut.Markup);
    }

    private sealed class FakeTransferRescheduleClient(
        IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.AvailableSlotDto> candidates,
        IReadOnlyDictionary<Guid, FlowOS.Web.Booking.RescheduleOutcome>? outcomesByBookingId)
        : FlowOS.Web.Booking.IRescheduleClient
    {
        public List<(Guid OriginalSlotId, Guid NewSlotId, IReadOnlyList<(Guid BookingId, Guid ClientId)> Participants)> TransferCalls { get; } = [];
        public List<(Guid Answer, Guid BookingId, Guid NewSlotId)> ProposeCalls { get; } = [];
        public List<string?> ProposeMessages { get; } = [];

        public Task<FlowOS.Web.Booking.RescheduleOutcome> ProposeTransferAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId hostActor, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId answerActor, Guid originalBookingId, Guid newSlotId, CancellationToken cancellationToken, string? message = null)
        {
            ProposeCalls.Add((answerActor.Value, originalBookingId, newSlotId));
            ProposeMessages.Add(message);
            return Task.FromResult(FlowOS.Web.Booking.RescheduleOutcome.Rescheduled);
        }

        private IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.AvailableSlotDto> _candidates = candidates;
        public void SetCandidates(IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.AvailableSlotDto> value) => _candidates = value;

        public Task<IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.AvailableSlotDto>> GetCandidateSlotsAsync(
            Guid tenantId, Guid excludeSlotId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
            => Task.FromResult(_candidates);

        public Task<FlowOS.Web.Booking.RescheduleOutcome> RescheduleAsync(
            Guid originalSlotId, Guid originalBookingId, Guid newSlotId,
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actor, CancellationToken cancellationToken)
            => throw new NotSupportedException("self-service reschedule is not exercised by these tests");

        public Task<FlowOS.Web.Booking.RescheduleOutcome> TransferAsync(
            Guid originalSlotId, Guid originalBookingId, Guid newSlotId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("the component calls TransferParticipantsAsync, never a single TransferAsync");

        public Task<IReadOnlyDictionary<Guid, FlowOS.Web.Booking.RescheduleOutcome>> TransferParticipantsAsync(
            Guid originalSlotId, Guid newSlotId, IReadOnlyList<(Guid BookingId, Guid ClientId)> participants,
            CancellationToken cancellationToken)
        {
            TransferCalls.Add((originalSlotId, newSlotId, participants));
            var outcomes = outcomesByBookingId ?? participants.ToDictionary(p => p.BookingId, _ => FlowOS.Web.Booking.RescheduleOutcome.Rescheduled);
            return Task.FromResult<IReadOnlyDictionary<Guid, FlowOS.Web.Booking.RescheduleOutcome>>(
                participants.ToDictionary(p => p.BookingId, p => outcomes.GetValueOrDefault(p.BookingId, FlowOS.Web.Booking.RescheduleOutcome.Rescheduled)));
        }
    }

    [Fact]
    public void AFacetRestoredAfterRender_AlsoRestoresOwnership()
    {
        // Zenbook's review of #3130. The first fix recomputed _canEdit and _canSeeSignUps on the facet
        // restore and left _ownsThisClass stale — so after the restore the host got «Провести заняття»
        // as intended AND was still offered «Записатися» on their own class. That is #2523 itself,
        // reachable from a shared URL.
        //
        // This asserts an ABSENCE, deliberately. #2523 is a rule about a key that must NOT be there, and
        // the assertion that survives a late-arriving facet is the negative one — a test that only checks
        // what appears cannot see a key that should have disappeared. The viewer is a host who is NOT the
        // instructor, which is the case the live run happened to miss: flow.kyiv's actor IS its slot's
        // instructor, so ownership passed through the other branch and hid this.
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", Guid.NewGuid(), 8, 4, "BookingOpen", null, null));
        UseSignUps();

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        // A FUTURE class deliberately: on a past one #3067 withholds the booking keys anyway, so the
        // absence would pass whether ownership was recomputed or not — a guard that cannot fail. The
        // conduct key needs a past class and is covered by the test above; these two properties cannot
        // share a fixture.
        cut.WaitForAssertion(() => Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Book"));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Join the waitlist");
    }

    [Fact]
    public void TheControlForTheOwnershipTest_ANonHostOnTheSameFixtureIsOfferedTheKey()
    {
        // The control Zenbook's review made explicit, and it is what gives the assertion above meaning.
        // "«Записатися» is absent" proves ownership was recomputed ONLY if the same fixture would
        // otherwise offer it — otherwise the absence could come from a full class, a past class (#3067),
        // or anything else, and the test would pass while measuring nothing.
        //
        // Both of us walked into exactly that today: an absence assertion on a June-2025 class, green
        // because #3067 withholds the key on any begun class regardless of ownership. A right-looking
        // result from the wrong cause, in the direction of "no defect here".
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", Guid.NewGuid(), 8, 4, "BookingOpen", null, null));
        UseSignUps();

        // Same slot, same time, same capacity — a viewer who owns nothing.
        var stranger = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(stranger)))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Book"));
    }

    [Fact]
    public void Missing_RendersNotFound()
    {
        UseClient(null);

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, Guid.NewGuid()).Add(p => p.AsPage, true));

        // #2557 — this message is localized now; under the invariant/EN test culture it renders in English.
        Assert.Contains("not found", cut.Markup);
    }

    // #2477 — the loading skeleton must reserve a placeholder for the one content block that is
    // UNCONDITIONAL in every loaded state. Since #6611 that is the four-facts block (every event has a start,
    // a duration and a capacity), which replaced the old capacity block; the people pair and the place block
    // reserve their own height beside it. Its absence was the single guaranteed source of the height jump on
    // resolve ("the sheet jerks as it opens").
    [Fact]
    public async Task Loading_ShowsFactsSkeleton_ReplacedByRealFactsOnResolve()
    {
        var id = Guid.NewGuid();
        var tcs = new TaskCompletionSource<EventDetailViewModel?>();
        Services.AddScoped<IEventDetailClient>(_ => new DelayedEventDetailClient(tcs.Task));
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => new FakeAttendanceAdminClient());
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        Assert.Contains("ev-skel--facts", cut.Markup);
        Assert.Contains("ev-skel--where", cut.Markup);
        Assert.DoesNotContain("ffd-dot", cut.Markup); // real content not yet rendered

        await cut.InvokeAsync(() => tcs.SetResult(
            new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null)));

        cut.WaitForAssertion(() => Assert.Contains("esv-state", cut.Markup));
        Assert.DoesNotContain("ev-skel--facts", cut.Markup);
    }


    // ── DEC-255 D21-S1 (#10431, boards EventTeacher / EventTeacherFind) — the leader of a class in a space she does not host tells the space she cannot come.

    private static readonly EventAccessResult LeaderAccess = new(
        PersonOccurrenceRoles.Teaching, EventAccess.For(new PersonOccurrence(Guid.NewGuid(), Upcoming, FlowOS.Modules.Scheduling.Domain.ValueObjects.OccurrenceRelationFlags.Leads, false, false), new EventFacts(), PersonOccurrenceRoles.Teaching));

    private (Guid SlotId, Guid Leader, Guid Tenant, ISubstitutionClient Api, IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut) RenderCannotCome(
        string status = "BookingOpen", DateTimeOffset? reportedAt = null, bool asHostOfTheSpace = false, EventAccessResult? access = null, FlowOS.Web.Booking.ClassRosterView? roster = null, string? studioSlug = null, FakeClassRosterClient? rosterClient = null)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var leader = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), "Простір Дихання", tenantId, "Олена", leader, 10, 7, status, null, null, StudioSlug: studioSlug));
        UseSignUps(Person("Анна Мороз"));
        Services.AddScoped<FlowOS.Web.Booking.ILeaderAddClient>(_ => new FakeLeaderAddClient());
        var api = Substitute.For<ISubstitutionClient>();
        api.GetLeaderReportAsync(Arg.Any<PlatformActorId>(), tenantId, id, Arg.Any<CancellationToken>()).Returns(reportedAt);
        Services.AddSingleton(api);
        UseFollowerDetail(access ?? LeaderAccess);
        Services.AddScoped<FlowOS.Web.Booking.IClassRosterClient>(_ => rosterClient ?? new FakeClassRosterClient(roster));
        JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}").SetupVoid("bringIntoView", _ => true).SetVoidResult();

        if (asHostOfTheSpace)
            ActivateHostFacet();
        var user = asHostOfTheSpace
            ? HostUser(leader, tenantId)
            : new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, leader.ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        return (id, leader, tenantId, api, cut);
    }

    // #10655 (board EventTeacher, DEC-377) — the leader of a class in a space she does not host is shown the owner view in its leader's form, not the old body.
    // #12188 (R2) — the host of the space who leads the class with her Host facet OFF is answered LeaderAndSpace by the roster; she sees her own class in the owner view's
    // leader form (the facet decides the dock), not the fallback body.
    [Fact]
    public void TheHostWhoLeads_WithTheHostFacetOff_GetsTheLeadersOwnerView_NotTheFallbackBody()
    {
        var (_, _, _, _, cut) = RenderCannotCome(roster: OwnerLeadsRoster(FlowOS.Web.Booking.ClassRosterRole.LeaderAndSpace));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Contains("Your class", cut.Find(".eov").TextContent);
        Assert.Empty(cut.FindAll(".ev-hero, .ev-where"));
        Assert.Empty(cut.FindAll(".ev-signup-row"));
    }

    [Fact]
    public void TheLeaderOfAnotherSpacesClass_SeesTheLeadersOwnerView_WithNotesAndNoSum_AndTheReplacementRow()
    {
        var (_, _, _, _, cut) = RenderCannotCome(roster: OwnerLeadsRoster(FlowOS.Web.Booking.ClassRosterRole.Leader));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        var text = cut.Find(".eov").TextContent.Replace("\u00A0", " ");
        Assert.Contains("Your class", text);
        Assert.Contains("Ірина Шевчук", text);
        Assert.Contains("note: після травми коліна", text);
        Assert.DoesNotContain("₴", text.Replace("300 ₴", string.Empty));
        Assert.Empty(cut.FindAll(".eov-strip:not(.eov-strip--three)"));
        Assert.Empty(cut.FindAll(".ev-hero, .ev-where"));
        Assert.Contains("Can't make it?", cut.Find("[data-testid=leader-cannot-come]").TextContent);
    }

    // #10828 layer 3f (boards EventTeacher, DeskEventTeacher): no row of the leader herself, and «Не зможете прийти?» is inside the view, right under the numbers.
    // #11644 — the key «Поділитися» is drawn on the four boards of the owner's sheet; the leader's form of a class in a space she does not host (board EventTeacher) has none, even though
    // the space has a public page to send people to (a slug is set, or the test would pass for the wrong reason).
    [Fact]
    public void TheLeaderOfAnotherSpacesClass_HasNoShareKey_EvenWhenTheSpaceHasAPublicPage()
    {
        SetupShare();
        var (_, _, _, _, cut) = RenderCannotCome(roster: OwnerLeadsRoster(FlowOS.Web.Booking.ClassRosterRole.Leader), studioSlug: "my-studio");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Empty(cut.FindAll(".eov-share"));
    }

    [Fact]
    public void TheLeadersOwnerView_DrawsNoLeaderRow_AndHasTheCannotComeRowRightUnderTheNumbers()
    {
        var (_, _, _, _, cut) = RenderCannotCome(roster: OwnerLeadsRoster(FlowOS.Web.Booking.ClassRosterRole.Leader));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Empty(cut.FindAll(".eov-face--leader"));
        var row = cut.Find(".eov [data-testid=leader-cannot-come]");
        Assert.Contains("eov-strip", row.PreviousElementSibling!.ClassList);
    }

    [Fact]
    public void TheLeadersOwnerView_HasNoSumCell_OnlyBookedPaidAndQueued()
    {
        var (_, _, _, _, cut) = RenderCannotCome(roster: OwnerLeadsRoster(FlowOS.Web.Booking.ClassRosterRole.Leader));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Equal(3, cut.FindAll(".eov-strip .eov-cell").Count);
    }

    // #10655 layer 2 (boards EventTeacher / DeskEventTeacher, DEC-416) — the leader's dock is «Розсилка» ONLY: «Змінити» and «Скасувати» are the host's, and «Назад» is not drawn.
    [Fact]
    public void TheLeadersDock_IsTheBroadcastKeyAlone_WithNoEditNoCancelAndNoBack()
    {
        Services.AddScoped<FlowOS.Web.Conversations.ISendToBookedClient>(_ => new FakeSendToBooked(withAccount: 2, withoutAccount: 0));
        var (_, _, _, _, cut) = RenderCannotCome(roster: OwnerLeadsRoster(FlowOS.Web.Booking.ClassRosterRole.Leader));
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Broadcast"));

        Assert.Equal(["Broadcast"], dock.AllKeys().Select(k => k.Label));
    }

    [Fact]
    public async Task TheLeadersBroadcastKey_OpensTheStep_ThatReadsThroughTheClientAsHer()
    {
        JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}").SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var fake = new FakeSendToBooked(withAccount: 2, withoutAccount: 1);
        Services.AddScoped<FlowOS.Web.Conversations.ISendToBookedClient>(_ => fake);
        var (_, _, _, _, cut) = RenderCannotCome(roster: OwnerLeadsRoster(FlowOS.Web.Booking.ClassRosterRole.Leader));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Broadcast"));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Broadcast").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal("3 people", cut.Find(".wtb-to-count").TextContent));
    }

    [Fact]
    public void ALeaderWhoseRosterIsRefused_HasNoBroadcastKey()
    {
        Services.AddScoped<FlowOS.Web.Conversations.ISendToBookedClient>(_ => new FakeSendToBooked(withAccount: 2, withoutAccount: 0));
        var (_, _, _, _, cut) = RenderCannotCome(roster: null);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-hero, .ev-where, [data-testid=leader-cannot-come]")));

        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Broadcast");
    }

    [Fact]
    public void TheLeaderOfAnotherSpacesClass_SeesTheRow_AndItsLinkOpensTheStep()
    {
        var (_, _, _, api, cut) = RenderCannotCome();

        cut.WaitForAssertion(() => Assert.Contains("Can't make it?", cut.Find("[data-testid=leader-cannot-come]").TextContent));
        cut.Find("button.ev-cannot-come-link").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Find a replacement?", cut.Find(".ev-find").TextContent);
            Assert.Contains("Простір Дихання", cut.Find(".ev-find-facts").TextContent);
            Assert.Contains("7 people", cut.Find(".ev-find-facts").TextContent);
            Assert.Empty(cut.FindAll("[data-testid=leader-cannot-come]"));
        });
        _ = api.DidNotReceiveWithAnyArgs().ReportLeaderCannotComeAsync(default, default, default, default);
    }

    [Fact]
    public async Task TheMainKeyOfTheStep_TellsTheSpace_AndTheRowThenSaysSo()
    {
        var (id, leader, tenant, api, cut) = RenderCannotCome();
        cut.WaitForAssertion(() => cut.Find("button.ev-cannot-come-link").Click());
        api.GetLeaderReportAsync(Arg.Any<PlatformActorId>(), tenant, id, Arg.Any<CancellationToken>()).Returns(Upcoming.AddDays(-1));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-find")));
        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Find a replacement").OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".ev-find"));
            Assert.Contains("You told the space you can't come", cut.Find("[data-testid=leader-cannot-come]").TextContent);
            Assert.Empty(cut.FindAll("button.ev-cannot-come-link"));
        });
        _ = api.Received(1).ReportLeaderCannotComeAsync(new PlatformActorId(leader), tenant, id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheNotNowKey_LeavesTheStep_AndTellsNobody()
    {
        var (_, _, _, api, cut) = RenderCannotCome();
        cut.WaitForAssertion(() => cut.Find("button.ev-cannot-come-link").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-find")));

        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Not now").OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".ev-find"));
            Assert.NotEmpty(cut.FindAll("button.ev-cannot-come-link"));
        });
        _ = api.DidNotReceiveWithAnyArgs().ReportLeaderCannotComeAsync(default, default, default, default);
    }

    [Theory]
    [InlineData("Cancelled")]
    [InlineData("Draft")]
    public void AClassThatIsCancelledOrADraft_OffersNoRow(string status)
    {
        var (_, _, _, _, cut) = RenderCannotCome(status);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-hero, .ffd, h1, .eov")));
        Assert.Empty(cut.FindAll("[data-testid=leader-cannot-come]"));
    }

    [Fact]
    public void TheHostOfTheSpace_IsOfferedNoRow_ThatEntryIsTheHostsOwn()
    {
        var (_, _, _, _, cut) = RenderCannotCome(asHostOfTheSpace: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.eov-add")));
        Assert.Empty(cut.FindAll("[data-testid=leader-cannot-come]"));
    }

    [Fact]
    public void APersonWhoDoesNotLeadTheClass_OrWhoseAccessLacksTheAction_IsOfferedNoRow()
    {
        var (_, _, _, _, cut) = RenderCannotCome(access: EventAccessResult.Nothing);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-hero, .ffd, h1, .eov")));
        Assert.Empty(cut.FindAll("[data-testid=leader-cannot-come]"));
    }

    // ── DEC-377 / #8350 — the detail of a class the person only FOLLOWS (board EventFollower) ──────

    private static readonly EventAccessResult FollowsOnly = new(
        PersonOccurrenceRoles.Following, EventAccess.For(new PersonOccurrence(Guid.NewGuid(), DateTimeOffset.UtcNow, FlowOS.Modules.Scheduling.Domain.ValueObjects.OccurrenceRelationFlags.None, false, true), new EventFacts(), PersonOccurrenceRoles.Following));

    private FakeEventAccessClient UseFollowerDetail(EventAccessResult answer)
    {
        var access = new FakeEventAccessClient(answer);
        Services.AddScoped<IEventAccessClient>(_ => access);
        return access;
    }

    [Fact]
    public void AFollower_SeesThePublicView_NoCountNoNames_AndTheOldBodyIsNotDrawn()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Інь-йога", Upcoming, Upcoming.AddMinutes(75), "Йога-лофт", Guid.NewGuid(), "Олена Коваль", Guid.NewGuid(), 12, 9, "BookingOpen", "Зал 2", 30000));
        UseFollowerDetail(FollowsOnly);

        var cut = RenderAsStudent(id);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".efv")));
        var text = cut.Find(".efv").TextContent;
        Assert.Contains("Є місця", text.Replace("There is room", "Є місця"));
        Assert.Contains("Олена Коваль", text);
        Assert.Contains("Зал 2", text);
        // The count of the booked (9 of 12) and the fill dots are what a follower is never told; the positive half is above: the follower view IS drawn.
        Assert.DoesNotContain("9", cut.Find(".efv-value").TextContent);
        Assert.Empty(cut.FindAll(".ffd-dot, .ev-where, .ev-hero"));
    }

    // #12055 — a follower who has never been to the space books their first class at its discounted figure, so the price row names it.
    [Fact]
    public void AFollower_EligibleForADiscountedFirstClass_SeesTheFirstClassPrice()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Інь-йога", Upcoming, Upcoming.AddMinutes(75), "Йога-лофт", Guid.NewGuid(), "Олена Коваль", Guid.NewGuid(), 12, 9, "BookingOpen", "Зал 2", 50000),
            trialEligible: true, trialIsDiscounted: true, trialDiscountedPriceKopecks: 30000);
        UseFollowerDetail(FollowsOnly);

        var cut = RenderAsStudent(id);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".efv")));
        var text = cut.Find(".efv").TextContent.Replace("\u00A0", " ");
        Assert.Contains("300", text);
        Assert.DoesNotContain("500", text);
    }

    // #9212 — the class description reaches the follower's view too; without one the view draws no paragraph.
    [Theory]
    [InlineData("Спокійна практика на глибоке розслаблення.", true)]
    [InlineData(null, false)]
    public void TheFollowersView_ShowsTheClassDescription_OnlyWhenThereIsOne(string? description, bool shown)
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Інь-йога", Upcoming, Upcoming.AddMinutes(75), "Йога-лофт", Guid.NewGuid(), "Олена Коваль", Guid.NewGuid(), 12, 9, "BookingOpen", "Зал 2", 30000, Description: description));
        UseFollowerDetail(FollowsOnly);

        var cut = RenderAsStudent(id);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".efv")));
        Assert.Equal(shown, cut.FindAll(".efv-desc").Count == 1);
        if (shown)
            Assert.Equal(description, cut.Find(".efv-desc").TextContent);
    }

    [Fact]
    public void AFullClass_SaysThereAreNoPlaces_NotHowManyAreBooked()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Інь-йога", Upcoming, Upcoming.AddMinutes(75), "Йога-лофт", Guid.NewGuid(), "Олена Коваль", null, 12, 12, "BookingOpen", null, null));
        UseFollowerDetail(FollowsOnly);

        var cut = RenderAsStudent(id);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".efv")));
        var seats = cut.FindAll(".efv-value")[0].TextContent;
        Assert.True(seats.Contains("No places left") || seats.Contains("Місць немає"));
        Assert.DoesNotContain("12", seats);
    }

    [Theory]
    [InlineData(PersonOccurrenceRoles.None)]
    [InlineData(PersonOccurrenceRoles.Attending)]
    [InlineData(PersonOccurrenceRoles.Following | PersonOccurrenceRoles.Attending)]
    public void ANonFollowOnlyRelation_IsShownTheStudentSheet_NotTheFollowerView(PersonOccurrenceRoles roles)
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Інь-йога", Upcoming, Upcoming.AddMinutes(75), "Йога-лофт", Guid.NewGuid(), "Олена Коваль", null, 12, 9, "BookingOpen", null, null));
        var access = UseFollowerDetail(new EventAccessResult(roles, EventView.Hidden));

        var cut = RenderAsStudent(id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".esv")));
        Assert.Empty(cut.FindAll(".efv"));
        Assert.Equal(1, access.Calls);   // the positive half: it WAS asked, and its answer is what kept the follower view away
    }

    // The stored relation is written by the outbox AFTER a booking, so right after the viewer's own action it still says «only a follow». The follower view must not outlive their own booking:
    // found live — a click on «Записатися» made the booking and the sheet went on showing «Є місця» and «Не стежити» with «Скасувати запис» on the dock.
    // EventFollower: in a sheet the dock is ONE wide «Записатися» (the sheet closes by swipe or scrim); on the page opened by a link «Назад» stays.
    // EventFollower (owner, 2026-10-22): «Записатися» from a follower asks the same question the class sheet asks — when to pay — and a default is never picked in silence.
    [Fact]
    public void TheFollowerView_DrawsThePayChoice_ThatTheDockKeyActsOn()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000));
        UseFollowerDetail(FollowsOnly);

        var cut = RenderAsStudent(id);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".efv")));
        var radios = cut.FindAll(".efv fieldset.ev-pay .ev-pay-opt input[type=radio]");
        Assert.Equal(2, radios.Count);
        Assert.True(radios[0].HasAttribute("checked"));

        cut.FindAll(".efv .ev-pay-opt input")[1].Change(true);

        cut.WaitForAssertion(() => Assert.Contains("Booking requires no payment", cut.Find(".efv .ev-pay-note").TextContent));
        Assert.Empty(cut.FindAll(".ev-hero"));   // the follower view is still the body: the choice is drawn INSIDE it, not by the old body
    }

    [Fact]
    public void TheFollowersDock_InASheetIsBookAlone_AndOnThePageBackAndBook()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Інь-йога", Upcoming, Upcoming.AddMinutes(75), "Йога-лофт", Guid.NewGuid(), "Олена Коваль", null, 12, 3, "BookingOpen", null, null));
        UseFollowerDetail(FollowsOnly);
        var dock = Services.GetRequiredService<ShellDockState>();

        var sheet = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<FlowOS.Web.Components.Shared.EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, false)));
        sheet.WaitForAssertion(() => Assert.Single(sheet.FindAll(".efv")));
        Assert.Equal(["Book"], dock.AllKeys().Select(k => k.Label));

        var page = RenderAsStudent(id);
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".efv")));
        Assert.Equal(["Back", "Book"], dock.AllKeys().Select(k => k.Label));
    }

    [Fact]
    public void AFollowerWhoHoldsABooking_IsNotShownTheFollowerView_WhateverTheStoredRelationStillSays()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Інь-йога", Upcoming, Upcoming.AddMinutes(75), "Йога-лофт", Guid.NewGuid(), "Олена Коваль", null, 12, 9, "BookingOpen", null, null),
            myBooking: Guid.NewGuid());
        var access = UseFollowerDetail(FollowsOnly);

        var cut = RenderAsStudent(id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='esv-state']")));   // #8301 — the booked head, not the follower view
        Assert.Empty(cut.FindAll(".efv"));
        Assert.Equal(1, access.Calls);   // the positive half: the stored relation WAS read and did say «follow only»; the booking is what overruled it
    }

    [Fact]
    public void JoiningTheQueue_LeavesTheFollowerView_AndTheAnswerIsSeen()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Інь-йога", Upcoming, Upcoming.AddMinutes(75), "Йога-лофт", Guid.NewGuid(), "Олена Коваль", null, 12, 12, "BookingOpen", null, null));
        UseFollowerDetail(FollowsOnly);

        var cut = RenderAsStudent(id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".efv")));
        var join = dock.AllKeys().Single(k => k.Label == "Join the waitlist");

        cut.InvokeAsync(() => join.OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".efv"));
            Assert.Contains("waitlist", cut.Markup, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void TheUnfollowLink_StopsTheFollowOfTheTeacher_AndClosesTheSheet()
    {
        var id = Guid.NewGuid();
        var teacher = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Інь-йога", Upcoming, Upcoming.AddMinutes(75), "Йога-лофт", Guid.NewGuid(), "Олена Коваль", teacher, 12, 9, "BookingOpen", null, null));
        UseFollowerDetail(FollowsOnly);
        var follows = new RecordingFollowClient { FollowsTeacher = true };
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => follows);
        var closed = 0;

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<FlowOS.Web.Components.Shared.EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true).Add(p => p.OnClose, EventCallback.Factory.Create(this, () => closed++))));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".efv-unfollow")));
        // Board EventFollower (#10471): «Прибрати з обраного», never the person (a name is not declined by code; «Веде» above says who).
        Assert.Contains("favorites", cut.Find(".efv-unfollow").TextContent);
        Assert.DoesNotContain("Олена", cut.Find(".efv-unfollow").TextContent);

        cut.Find(".efv-unfollow").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal([(teacher, false)], follows.TeacherToggles);
            Assert.Empty(follows.StudioToggles);
            Assert.Equal(1, closed);
        });
    }

    [Fact]
    public void WhenTheFollowIsOfTheSpace_TheLinkNamesTheSpace_AndStopsThatFollow()
    {
        var id = Guid.NewGuid();
        var space = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Інь-йога", Upcoming, Upcoming.AddMinutes(75), "Йога-лофт", space, "Олена Коваль", Guid.NewGuid(), 12, 9, "BookingOpen", null, null));
        UseFollowerDetail(FollowsOnly);
        var follows = new RecordingFollowClient { FollowsTeacher = false };
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => follows);

        var cut = RenderAsStudent(id);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".efv-unfollow")));
        Assert.Contains("favorites", cut.Find(".efv-unfollow").TextContent);
        Assert.DoesNotContain("Йога-лофт", cut.Find(".efv-unfollow").TextContent);

        cut.Find(".efv-unfollow").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal([(space, false)], follows.StudioToggles);
            Assert.Empty(follows.TeacherToggles);
        });
    }

    private sealed class RecordingFollowClient : FlowOS.Web.Student.IFollowClient
    {
        public bool FollowsTeacher { get; init; }
        public List<(Guid Id, bool Follow)> TeacherToggles { get; } = [];
        public List<(Guid Id, bool Follow)> StudioToggles { get; } = [];

        public Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken) => Task.FromResult(FollowsTeacher);
        public Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken) { TeacherToggles.Add((teacher.Value, follow)); return Task.CompletedTask; }
        public Task<bool> IsFollowingStudioAsync(PlatformActorId student, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studio, CancellationToken cancellationToken) => Task.FromResult(!FollowsTeacher);
        public Task SetFollowingStudioAsync(PlatformActorId student, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studio, bool follow, CancellationToken cancellationToken) { StudioToggles.Add((studio.Value, follow)); return Task.CompletedTask; }
        public Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken) => Task.FromResult(FollowsTeacher);
        public Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> FollowsAnyoneAsync(PlatformActorId follower, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    // ── #7377 / D17-O7 (board OnlineHyb) — a hybrid class asks how the student attends ──

    // #14109 / DEC-233 — as many booked as the hall holds: online has no limit, so the key books; there is no queue to stand in.
    [Fact]
    public async Task HybridClass_WithAFullHall_AndAsManyBooked_IsStillBooked_NotQueuedFor()
    {
        var id = Guid.NewGuid();
        UseClient(HybridModel(id, hallBooked: 8) with { Booked = 8 });
        var cut = RenderAsStudent(id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Book"));

        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Join the waitlist");
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(_fake!.Registered));
        Assert.Equal(FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.Online, _fake!.RegisteredMode);
    }

    // Somebody who already waits for a hall seat keeps the way out of the queue.
    [Fact]
    public void HybridClass_WithAFullHall_KeepsTheWayOutForWhoeverWaits()
    {
        var id = Guid.NewGuid();
        var model = HybridModel(id, hallBooked: 8) with { Booked = 8 };
        UseClient(model, myQueueEntry: new FlowOS.Web.Booking.StudentQueuedEntryDto(Guid.NewGuid(), model.TenantId!.Value, "My Studio", id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), 1));
        JSInterop.Setup<string>("flowosPushPermission").SetResult("default");
        var cut = RenderAsStudent(id);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Leave the queue"));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Book");
    }

    private static EventDetailViewModel HybridModel(Guid id, int hallBooked = 4, string format = "Hybrid") =>
        new(id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, null,
            Format: format, HallBooked: hallBooked, MeetingProvider: "GoogleMeet");

    [Fact]
    public void HybridClass_OffersTheSegment_ThatFollowsTheHall_AndTheRoomRow()
    {
        var id = Guid.NewGuid();
        UseClient(HybridModel(id));

        var cut = RenderAsStudent(id);

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=attendance-choice]")));
        Assert.Equal(2, cut.FindAll("[data-testid=attendance-choice] [role=radio]").Count);
        Assert.Contains("In the hall · 4 seats", cut.Markup, StringComparison.Ordinal);

        cut.FindAll("[data-testid=attendance-choice] [role=radio]")[1].Click();

        cut.WaitForAssertion(() => Assert.Contains("Google Meet", cut.Find("[data-testid=attendance-row]").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task HybridClass_BooksTheChosenMode()
    {
        var id = Guid.NewGuid();
        UseClient(HybridModel(id));
        var cut = RenderAsStudent(id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        cut.FindAll("[data-testid=attendance-choice] [role=radio]")[1].Click();
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(_fake!.Registered));
        Assert.Equal(FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.Online, _fake!.RegisteredMode);
    }

    [Fact]
    public async Task HybridClass_WithAFullHall_DefaultsToOnline_AndNeverRefusesIt()
    {
        var id = Guid.NewGuid();
        UseClient(HybridModel(id, hallBooked: 8));
        var cut = RenderAsStudent(id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        var radios = cut.FindAll("[data-testid=attendance-choice] [role=radio]");
        Assert.Equal("false", radios[0].GetAttribute("aria-checked"));
        Assert.Equal("true", radios[1].GetAttribute("aria-checked"));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(_fake!.Registered));
        Assert.Equal(FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.Online, _fake!.RegisteredMode);
    }

    [Theory]
    [InlineData("InPerson")]
    [InlineData("Online")]
    public void AClassThatIsNotHybrid_AsksNothing(string format)
    {
        var id = Guid.NewGuid();
        UseClient(HybridModel(id, format: format));

        var cut = RenderAsStudent(id);

        cut.WaitForAssertion(() => Assert.Contains("Вечірня віньяса", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("[data-testid=attendance-choice]"));
    }

    // #7789 (boards BookedSheetNote, BookedSheetNoteEdit) — the booked student's own note: the row, its sheet and what «Зберегти» sends. Null from the client draws no row.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Уперше на віньясі")]
    public void ABookedStudent_SeesHerNote_AndSavesANewOne(string? stored)
    {
        var id = Guid.NewGuid();
        var booking = Guid.NewGuid();
        var model = HybridModel(id);
        StudentNotes.GetOwnAsync(model.TenantId!.Value, booking, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(stored is null ? null : new FlowOS.Web.Booking.OwnStudentNote(stored));
        StudentNotes.SetAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<PlatformActorId>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(true);
        UseClient(model, myBooking: booking);
        var cut = RenderAsStudent(id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=esv-where-sub], [data-testid=esv-space]")));

        if (stored is null)
        {
            Assert.Empty(cut.FindAll("[data-testid=esv-note]"));
            return;
        }

        // A key printed instead of its words is a key in the wrong resource.
        Assert.DoesNotContain("EventStudent.", cut.Markup, StringComparison.Ordinal);
        cut.WaitForElement("[data-testid=esv-note] button").Click();
        var field = cut.WaitForElement("textarea[name=booking-note]");
        Assert.DoesNotContain("EventStudent.", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("500", field.GetAttribute("maxlength"));
        field.Change("Прийду трохи раніше");
        var save = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys!.Single(k => k.IconName == "check");
        cut.InvokeAsync(() => save.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("textarea[name=booking-note]")));
        Assert.Contains("Прийду трохи раніше", cut.Find("[data-testid=esv-note]").TextContent);
        StudentNotes.Received(1).SetAsync(model.TenantId!.Value, booking, Arg.Any<PlatformActorId>(), "Прийду трохи раніше", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void HybridClass_ABookedStudentBeforeTheStart_CanMoveOnline()
    {
        var id = Guid.NewGuid();
        _hybridMyMode = FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.InPerson;
        UseClient(HybridModel(id), myBooking: Guid.NewGuid());
        var cut = RenderAsStudent(id);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=attendance-choice] [role=radio]").Count));
        Assert.Equal("true", cut.FindAll("[data-testid=attendance-choice] [role=radio]")[0].GetAttribute("aria-checked"));

        cut.FindAll("[data-testid=attendance-choice] [role=radio]")[1].Click();

        cut.WaitForAssertion(() => Assert.Equal(
            [FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.Online], _fake!.ChangeCalls));
        cut.WaitForAssertion(() => Assert.Equal("true", cut.FindAll("[data-testid=attendance-choice] [role=radio]")[1].GetAttribute("aria-checked")));
    }

    // #10379 — a person who attends a HYBRID class online is not in the hall: the premises' planned outage is none of theirs, while a person who attends in person sees it.
    [Fact]
    public void HybridClass_BookedOnline_HasNoPowerRow()
    {
        var id = Guid.NewGuid();
        _hybridMyMode = FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.Online;
        UseClient(HybridModel(id) with { PowerOutage = new EventPowerOutage("18:00–22:00", HasGenerator: false) }, myBooking: Guid.NewGuid());

        var cut = RenderAsStudent(id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=esv]")));   // the positive half: the facts ARE drawn
        Assert.Empty(cut.FindAll("[data-testid=ev-power]"));
    }

    [Fact]
    public void HybridClass_BookedInPerson_HasThePowerRow()
    {
        var id = Guid.NewGuid();
        _hybridMyMode = FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.InPerson;
        UseClient(HybridModel(id) with { PowerOutage = new EventPowerOutage("18:00–22:00", HasGenerator: false) }, myBooking: Guid.NewGuid());

        var cut = RenderAsStudent(id);

        cut.WaitForAssertion(() => Assert.Contains("18:00–22:00", cut.Find("[data-testid=ev-power]").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void HybridClass_ARefusedMoveIntoAFullHall_SaysSo_AndKeepsTheMode()
    {
        var id = Guid.NewGuid();
        _hybridMyMode = FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.Online;
        UseClient(HybridModel(id), myBooking: Guid.NewGuid());
        var cut = RenderAsStudent(id);
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=attendance-choice] [role=radio]").Count));
        _fake!.ChangeResult = AttendanceChangeOutcome.HallFull;

        cut.FindAll("[data-testid=attendance-choice] [role=radio]")[0].Click();

        cut.WaitForAssertion(() => Assert.Contains("no seats left", cut.Markup, StringComparison.Ordinal));
        Assert.Equal("true", cut.FindAll("[data-testid=attendance-choice] [role=radio]")[1].GetAttribute("aria-checked"));
    }

    // ── #6978 / DEC-163 — an online class: «Місце» · «Онлайн», «Приєднатись», and the line before the window ──

    private const string OnlineRoom = "https://zoom.us/j/123456789?room=main";

    private static EventDetailViewModel OnlineModel(Guid id, string format = "Online") =>
        new(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, null,
            Format: format);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderAsStudentWithIntent(Guid slotId, EventDetailIntent intent) =>
        Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, slotId).Add(p => p.AsPage, true).Add(p => p.Intent, intent)));

    // #8762 (D15-W5, boards SwipeStudent) — a swipe key opens the sheet INTO the step its own dock key opens, under the same guards.
    [Fact]
    public void CancelIntent_OnABookedUpcomingClass_OpensTheCancelStep()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid());
        UseTransfer([]);

        var cut = RenderAsStudentWithIntent(id, EventDetailIntent.Cancel);

        // #10945 — the step is a FlowConfirmStep and its one key is the key that opened it, never «Confirm».
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-confirm-step]")));
        Assert.Contains(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.Label == "Cancel booking");
        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.Label == "Confirm");
    }

    // #10945 (boards BookedCancel, DeskBookedCancel; owner 2026-11-19, variant A) — the step REPLACES the content of the booked sheet: no head, no facts, no hero; it names the class and what becomes of the
    // payment. The control is the same sheet outside the step (the next test), which draws the head.
    [Fact]
    public void CancelStep_OfABookedStudent_ReplacesTheBookedSheet_NamesTheClassAndTheMoney()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid());
        UseTransfer([]);

        var cut = RenderAsStudentWithIntent(id, EventDetailIntent.Cancel);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-confirm-step]")));
        Assert.Empty(cut.FindAll("[data-testid='esv-state']"));
        Assert.Empty(cut.FindAll(".ev-hero"));
        Assert.Contains("Ранкова Hatha", cut.Find(".fcs-facts").TextContent);
        Assert.Contains("goes to the queue", cut.Find(".fcs-consequences").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    // #10945 (boards BookedCancel / BookedCancelPlan / BookedCancelUnpaid, owner 2026-11-19): the money line follows how the booking was paid, and says nothing when nothing was paid —
    // a refund that will not come is never promised. The last words are always the queue.
    [Theory]
    [InlineData(BookingPaymentMark.Paid, "back to your card")]
    [InlineData(BookingPaymentMark.Membership, "back to your membership")]
    [InlineData(BookingPaymentMark.None, null)]
    [InlineData(BookingPaymentMark.AwaitingPayment, null)]
    [InlineData(BookingPaymentMark.Refunded, null)]
    public void CancelStep_TheMoneyLineFollowsHowTheBookingWasPaid(BookingPaymentMark mark, string? expectedPhrase)
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid(),
            paymentState: new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: false, HasOutstandingDebt: false, Mark: mark));
        UseTransfer([]);

        var cut = RenderAsStudentWithIntent(id, EventDetailIntent.Cancel);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-confirm-step]")));
        var line = cut.Find(".fcs-consequences").TextContent;
        Assert.EndsWith("goes to the queue.", line.Trim());
        if (expectedPhrase is null)
        {
            Assert.DoesNotContain("card", line);
            Assert.DoesNotContain("membership", line);
            Assert.DoesNotContain("payment", line);
        }
        else
        {
            Assert.Contains(expectedPhrase, line);
        }
    }

    // A client that throws must not leave the key dead (_busy is reset), so the student can press it again.
    [Fact]
    public async Task CancelStep_AClientThatThrows_LeavesTheKeyLive()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid());
        UseTransfer([]);
        var cut = RenderAsStudentWithIntent(id, EventDetailIntent.Cancel);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-confirm-step]")));
        _fake!.CancelThrows = true;
        var dock = Services.GetRequiredService<ShellDockState>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Cancel booking").OnClick.InvokeAsync()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Cancel booking").OnClick.InvokeAsync()));

        // The second press reaches the client again: with _busy stuck at true it would return before the call.
        Assert.Equal(2, _fake.CancelCalls.Count);
    }

    // The step's dock is ONE key — the one that opened it, in the middle cell (D52-K20); no «Назад» in a sheet (D52-E2). The way back is Esc (js/confirm-step.js calls EscapePressed), which returns to
    // the booked sheet and cancels nothing.
    [Fact]
    public async Task CancelStep_HasOneKey_AndEscapeReturnsToTheBookedSheet_CancellingNothing()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid());
        UseTransfer([]);
        var cut = RenderAsStudentWithIntent(id, EventDetailIntent.Cancel);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-confirm-step]")));
        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!);
        Assert.Equal("Cancel booking", key.Label);

        await cut.InvokeAsync(() => cut.FindComponent<FlowConfirmStep>().Instance.EscapePressed());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='esv-state']")));
        Assert.Empty(cut.FindAll("[data-confirm-step]"));
        Assert.Empty(_fake!.CancelCalls);
    }

    [Fact]
    public void NoStep_OfABookedStudent_DrawsTheSameBookedSheet()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid());
        UseTransfer([]);

        var cut = RenderAsStudentWithIntent(id, EventDetailIntent.None);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='esv-state']")));
        Assert.NotEmpty(cut.FindAll("[data-testid='esv']"));
        Assert.Empty(cut.FindAll(".ev-hero"));
    }

    [Fact]
    public void CancelIntent_WithoutABooking_StaysOnThePlainView()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000));
        UseTransfer([]);

        var cut = RenderAsStudentWithIntent(id, EventDetailIntent.Cancel);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-hero, .ev-title, h1, h2")));
        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.Label == "Confirm");
    }

    [Fact]
    public void NoIntent_OnABookedUpcomingClass_StaysOnThePlainView()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid());
        UseTransfer([]);

        var cut = RenderAsStudentWithIntent(id, EventDetailIntent.None);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-hero, .ev-title, h1, h2")));
        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.Label == "Confirm");
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderAsStudent(Guid slotId) =>
        Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, slotId).Add(p => p.AsPage, true)));

    [Fact]
    public void OnlineClass_InsideTheJoinWindow_OffersJoinOnTheDock_AndOpensTheRoomThroughAHiddenLink()
    {
        var id = Guid.NewGuid();
        UseClient(OnlineModel(id), myBooking: Guid.NewGuid(),
            onlineJoin: new FlowOS.Web.Booking.OnlineJoinResult(
                FlowOS.Web.Booking.OnlineJoinState.Revealed, FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(OnlineRoom)));

        var cut = RenderAsStudent(id);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Join"));
        var link = cut.Find("a.ev-join-link");
        Assert.Equal(OnlineRoom, link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", link.GetAttribute("rel"));
        Assert.Equal("true", link.GetAttribute("aria-hidden"));
        // The link is an attribute of the hidden anchor and appears as TEXT nowhere.
        Assert.DoesNotContain(OnlineRoom, cut.Markup.Replace($"href=\"{OnlineRoom}\"", string.Empty));
        Assert.Contains("Online", cut.Find("[data-testid='esv']").TextContent);   // #8301 — «Де · Онлайн» on the booked sheet
    }

    // #10376 — a view that REPLACES the body (the follower's here; the host's EventOwnerView is the same shape) used to leave the hidden anchor undrawn while the dock still carried the join key, so pressing it
    // called activate() with an empty ElementReference and killed the circuit. The anchor now lives outside the view chain, so it is drawn whichever view is shown, and the link is still never printed.
    [Fact]
    public void OnlineClass_ARevealedLink_HasItsHiddenAnchor_EvenWhenAViewReplacesTheBody()
    {
        var id = Guid.NewGuid();
        // A studio-less class asks the join read for any viewer, so the view that replaces the body is the only variable.
        UseClient(new EventDetailViewModel(
                SlotId: id, Title: "Онлайн", StartUtc: Upcoming, EndUtc: Upcoming.AddHours(1),
                StudioName: string.Empty, TenantId: null, InstructorDisplayName: string.Empty, InstructorActorId: null,
                Capacity: 8, Booked: 0, Status: "BookingOpen", HallName: null, PriceKopecks: null,
                OwnerActorId: Guid.NewGuid(), Format: "Online"),
            onlineJoin: new FlowOS.Web.Booking.OnlineJoinResult(
                FlowOS.Web.Booking.OnlineJoinState.Revealed, FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(OnlineRoom)));
        UseFollowerDetail(FollowsOnly);

        var cut = RenderAsStudent(id);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".efv")));
        var link = cut.Find("a.ev-join-link");
        Assert.Equal(OnlineRoom, link.GetAttribute("href"));
        Assert.Equal("true", link.GetAttribute("aria-hidden"));
        Assert.DoesNotContain(OnlineRoom, cut.Markup.Replace($"href=\"{OnlineRoom}\"", string.Empty));
    }

    // #10414 (D17-O3 cancelled) — a participant's «Приєднатись» joins in ONE tap: the join command runs once, the room opens once, and no sheet comes first.
    [Fact]
    public async Task OnlineClass_ParticipantsJoinKey_RunsTheJoinCommandAndOpensTheRoom_InOneTap()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var activated = stepScroll.SetupVoid("activate", _ => true);
        activated.SetVoidResult();
        var id = Guid.NewGuid();
        UseClient(OnlineModel(id), myBooking: Guid.NewGuid(),
            onlineJoin: new FlowOS.Web.Booking.OnlineJoinResult(
                FlowOS.Web.Booking.OnlineJoinState.Revealed, FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(OnlineRoom)));
        var cut = RenderAsStudent(id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Join"));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Join").OnClick.InvokeAsync());

        Assert.Equal(1, _fake!.JoinCommandCalls);
        Assert.Single(activated.Invocations);
        Assert.Empty(cut.FindAll(".shs"));
    }

    // #10414 — «Приєднатися» of the feed opens the sheet INTO the join: the command runs once and the room opens once, with no second tap and no sheet.
    [Fact]
    public async Task OnlineClass_TheFeedsJoinIntent_JoinsAtOnce_WithoutASecondTap()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var activated = stepScroll.SetupVoid("activate", _ => true);
        activated.SetVoidResult();
        var id = Guid.NewGuid();
        UseClient(OnlineModel(id), myBooking: Guid.NewGuid(),
            onlineJoin: new FlowOS.Web.Booking.OnlineJoinResult(
                FlowOS.Web.Booking.OnlineJoinState.Revealed, FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(OnlineRoom)));

        var cut = RenderAsStudentWithIntent(id, EventDetailIntent.Join);

        cut.WaitForAssertion(() => Assert.Equal(1, _fake!.JoinCommandCalls));
        Assert.Single(activated.Invocations);
        Assert.Empty(cut.FindAll(".shs"));
    }

    // The control: the same class opened plainly joins nothing — the intent is what asks for it.
    [Fact]
    public void OnlineClass_OpenedPlainly_JoinsNothing()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var activated = stepScroll.SetupVoid("activate", _ => true);
        activated.SetVoidResult();
        var id = Guid.NewGuid();
        UseClient(OnlineModel(id), myBooking: Guid.NewGuid(),
            onlineJoin: new FlowOS.Web.Booking.OnlineJoinResult(
                FlowOS.Web.Booking.OnlineJoinState.Revealed, FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(OnlineRoom)));

        var cut = RenderAsStudentWithIntent(id, EventDetailIntent.None);

        cut.WaitForAssertion(() => Assert.Contains(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.Label == "Join"));
        Assert.Equal(0, _fake!.JoinCommandCalls);
        Assert.Empty(activated.Invocations);
    }

    // The window closed before the sheet loaded: the intent finds nothing Revealed, opens nothing and the sheet stays plain.
    [Fact]
    public void OnlineClass_TheFeedsJoinIntent_OpensNothing_WhenTheWindowIsNotOpen()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var activated = stepScroll.SetupVoid("activate", _ => true);
        activated.SetVoidResult();
        var id = Guid.NewGuid();
        UseClient(OnlineModel(id), myBooking: Guid.NewGuid(), onlineJoin: FlowOS.Web.Booking.OnlineJoinResult.NotAvailable);

        var cut = RenderAsStudentWithIntent(id, EventDetailIntent.Join);

        cut.WaitForAssertion(() => Assert.Contains("Ранкова Hatha", cut.Markup));
        Assert.Equal(0, _fake!.JoinCommandCalls);
        Assert.Empty(activated.Invocations);
    }

    // A window that closed since the key was drawn: the answer is not-Revealed, the key goes and nothing is opened.
    [Fact]
    public async Task OnlineClass_IfTheWindowClosedSinceTheKeyWasDrawn_TheTapOpensNothing_AndTheKeyGoes()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var activated = stepScroll.SetupVoid("activate", _ => true);
        activated.SetVoidResult();
        var id = Guid.NewGuid();
        UseClient(OnlineModel(id), myBooking: Guid.NewGuid(),
            onlineJoin: new FlowOS.Web.Booking.OnlineJoinResult(
                FlowOS.Web.Booking.OnlineJoinState.Revealed, FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(OnlineRoom)));
        var cut = RenderAsStudent(id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Join"));
        _fake!.OnlineJoin = FlowOS.Web.Booking.OnlineJoinResult.NotAvailable;

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Join").OnClick.InvokeAsync());

        Assert.Empty(activated.Invocations);
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Join");
    }

    // The control: the class's host keeps the DIRECT key (D17-O2 — their action is «Відкрити», a later slice), so no sheet opens.
    [Fact]
    public async Task OnlineClass_TheOwningPractitionersJoinKey_DoesNotOpenTheSheet()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        var activated = stepScroll.SetupVoid("activate", _ => true);
        activated.SetVoidResult();
        var id = Guid.NewGuid();
        var ownerActorId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(
                SlotId: id, Title: "Особисте заняття", StartUtc: Upcoming, EndUtc: Upcoming.AddHours(1),
                StudioName: string.Empty, TenantId: null, InstructorDisplayName: string.Empty, InstructorActorId: null,
                Capacity: 8, Booked: 0, Status: "BookingOpen", HallName: null, PriceKopecks: null,
                OwnerActorId: ownerActorId, Format: "Online"),
            onlineJoin: new FlowOS.Web.Booking.OnlineJoinResult(
                FlowOS.Web.Booking.OnlineJoinState.Revealed, FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(OnlineRoom)));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(ownerActorId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Open"));
        var joinKey = dock.AllKeys().Single(k => k.Label == "Open");

        await cut.InvokeAsync(() => joinKey.OnClick.InvokeAsync());

        Assert.Equal(1, _fake!.JoinCommandCalls);
        Assert.Single(activated.Invocations);
        Assert.Empty(cut.FindAll(".shs"));
    }

    [Fact]
    public void OnlineClass_BeforeTheJoinWindow_HasNoJoinKey_ButSaysWhenTheLinkOpens()
    {
        var id = Guid.NewGuid();
        UseClient(OnlineModel(id), myBooking: Guid.NewGuid(),
            onlineJoin: new FlowOS.Web.Booking.OnlineJoinResult(FlowOS.Web.Booking.OnlineJoinState.NotYetOpen, OpensAtUtc: Upcoming.AddMinutes(-30)));

        var cut = RenderAsStudent(id);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Join");
        Assert.Empty(cut.FindAll("a.ev-join-link"));
        Assert.Contains(cut.FindAll("p.ev-terms"), p => p.TextContent.Contains("The link opens at"));
    }

    [Fact]
    public void OnlineClass_WhenTheReadSaysNotAvailable_DrawsNeitherKeyNorLine()
    {
        var id = Guid.NewGuid();
        UseClient(OnlineModel(id), myBooking: Guid.NewGuid());

        var cut = RenderAsStudent(id);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Join");
        Assert.Empty(cut.FindAll("a.ev-join-link"));
        Assert.DoesNotContain("The link opens at", cut.Markup);
    }

    [Fact]
    public void InPersonClass_NeverAsksTheJoinRead_AndDrawsNoPlaceRow()
    {
        var id = Guid.NewGuid();
        UseClient(OnlineModel(id, format: "InPerson"), myBooking: Guid.NewGuid());

        var cut = RenderAsStudent(id);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Equal(0, _fake!.OnlineJoinCalls);
        Assert.DoesNotContain(cut.FindAll(".fef-row"), r => r.TextContent.Contains("Online"));
    }

    [Fact]
    public void OnlineClass_AStrangerWithNoBooking_IsNeverAskedTheJoinRead()
    {
        var id = Guid.NewGuid();
        UseClient(OnlineModel(id));

        var cut = RenderAsStudent(id);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Equal(0, _fake!.OnlineJoinCalls);
    }

    private sealed class DelayedEventDetailClient : IEventDetailClient
    {
        // #4344 — production's own window, not a convenient one: a stub returning Zero would let every
        // fixture keep its cancel key and hide the gate this suite is meant to exercise.
        public TimeSpan CancellationWindow => TimeSpan.FromHours(24);

        private readonly Task<EventDetailViewModel?> _pending;
        public DelayedEventDetailClient(Task<EventDetailViewModel?> pending) { _pending = pending; }
        public Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken ct) => _pending;
        public Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, BookingPayTiming timing, CancellationToken ct)
            => Task.FromResult(RegisterOutcome.Booked);
        public Task<RegisterOutcome> JoinWaitlistAsync(Guid slotId, PlatformActorId actor, CancellationToken ct)
            => Task.FromResult(RegisterOutcome.Waitlisted);
        public Task<Guid?> GetMyBookingIdAsync(Guid slotId, PlatformActorId actor, CancellationToken ct)
            => Task.FromResult<Guid?>(null);
        public Task<FlowOS.Web.Booking.TrialEligibility> GetTrialEligibilityAsync(Guid slotId, PlatformActorId actor, CancellationToken ct) => Task.FromResult(FlowOS.Web.Booking.TrialEligibility.None);
        public Task<(bool IsTrial, bool IsDiscounted)> IsMyBookingTrialAsync(Guid slotId, Guid bookingId, PlatformActorId actor, CancellationToken ct) => Task.FromResult((false, false));
        public Task<CancelOutcome> CancelAsync(Guid slotId, Guid bookingId, string reasonCode, CancellationToken ct)
            => Task.FromResult(CancelOutcome.Cancelled);
        public Task<bool> HasUsableMembershipAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken ct)
            => Task.FromResult(false);
        // #5569 — this fixture exists to hold the FIRST load open (the skeleton assertions); nothing in it
        // reaches the booking step, so the flow it reports never decides anything.
        public Task<BookingPayFlow> GetBookingPayFlowAsync(Guid slotId, CancellationToken ct)
            => Task.FromResult(BookingPayFlow.StudioOnly);
        public Task<BookingPaymentState?> GetBookingPaymentStateAsync(Guid slotId, Guid bookingId, CancellationToken ct)
            => Task.FromResult<BookingPaymentState?>(null);
        public Task<OnlineCheckoutResult?> InitiateBookingPaymentAsync(
            Guid slotId, Guid bookingId, PlatformActorId actor, string callbackUrl, string monobankWebHookUrl,
            string returnUrl, CancellationToken ct)
            => Task.FromResult<OnlineCheckoutResult?>(null);
        public Task<OnlineCheckoutResult?> InitiateGuestBookingPaymentAsync(string token, string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken ct)
            => Task.FromResult<OnlineCheckoutResult?>(null);
        public Task<FlowOS.Web.Practitioner.PractitionerCalendarConflictDto?> GetCalendarConflictAsync(Guid slotId, PlatformActorId instructorActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct)
            => Task.FromResult<FlowOS.Web.Practitioner.PractitionerCalendarConflictDto?>(null);
    }

    private sealed class NullFollowClient : FlowOS.Web.Student.IFollowClient
    {
        public Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingStudioAsync(PlatformActorId student, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studio, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingStudioAsync(PlatformActorId student, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studio, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> FollowsAnyoneAsync(PlatformActorId follower, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class FakeEventDetailClient : IEventDetailClient
    {
        public FlowOS.Web.Booking.CouponOffer? Coupon { get; init; }

        public Task<FlowOS.Web.Booking.CouponOffer?> GetCouponOfferAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(Coupon);

        public FlowOS.Modules.Attendance.Application.Queries.StudentMark MyMark { get; init; }

        public Task<FlowOS.Modules.Attendance.Application.Queries.StudentMark> GetMyMarkAsync(Guid slotId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(MyMark);

        // #10655 (board EventQueue) — what the viewer's membership would hold after this class; null = pays per class.
        public FlowOS.Web.Booking.MembershipVisitsLeft? MembershipLeftAfter { get; set; }

        public Task<FlowOS.Web.Booking.MembershipVisitsLeft?> GetMembershipVisitsLeftAfterAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken ct)
            => Task.FromResult(MembershipLeftAfter);

        // #4344 — production's own window, not a convenient one: a stub returning Zero would let every
        // fixture keep its cancel key and hide the gate this suite is meant to exercise.
        public TimeSpan CancellationWindow => TimeSpan.FromHours(24);

        // #6184 — mutable (not readonly) so a test can simulate the server-side model changing between
        // GetAsync calls, e.g. after a booking is created, the same way a real re-fetch would observe it.
        private EventDetailViewModel? _model;
        public int GetAsyncCallCount { get; private set; }
        private readonly Guid? _myBooking;
        private readonly bool _hasMembership;
        private readonly bool _trialEligible;
        // #3674 — the viewer's OWN confirmed booking is itself a trial, distinct from _trialEligible (can a
        // NEW one still be claimed).
        private readonly bool _myBookingIsTrial;
        // #5000 — whether the trial (offered or the viewer's own booking) runs under the studio's
        // Discounted mode rather than Free.
        private readonly bool _trialIsDiscounted;
        // #4471 — the practitioner's own calendar-conflict flag (Feature #4401).
        private readonly bool _hasCalendarConflict;
        // #6709 — the viewer's own face and name, for the one row a booked student sees.
        public FlowOS.Web.Scheduling.MyParticipantView? MyParticipant { get; set; }
        public Task<FlowOS.Web.Scheduling.MyParticipantView?> GetMyParticipantAsync(PlatformActorId actor, CancellationToken ct) => Task.FromResult(MyParticipant);
        public bool Registered { get; private set; }
        // #8762 layer 9 — the viewer's own place in the queue, and the entries the viewer left.
        public FlowOS.Web.Booking.StudentQueuedEntryDto? MyQueueEntry { get; set; }
        public List<Guid> LeftQueues { get; } = [];
        public bool LeaveQueueThrows { get; set; }
        // #7353 layer 2 — the seat offered to the viewer, and what the sheet did with it.
        public FlowOS.Web.Booking.StudentSeatOfferDto? MyOffer { get; set; }
        public List<Guid> AcceptedOffers { get; } = [];
        public List<Guid> DeclinedOffers { get; } = [];
        public Task<FlowOS.Web.Booking.StudentSeatOfferDto?> GetMyOfferAsync(Guid slotId, PlatformActorId actor, CancellationToken ct)
            => Task.FromResult(MyOffer is { } offer && !AcceptedOffers.Contains(offer.EntryId) && !DeclinedOffers.Contains(offer.EntryId) ? offer : null);
        public Task<bool> AcceptMyOfferAsync(Guid slotId, Guid entryId, PlatformActorId actor, CancellationToken ct)
        {
            AcceptedOffers.Add(entryId);
            return Task.FromResult(true);
        }
        public Task<bool> DeclineMyOfferAsync(Guid slotId, Guid entryId, PlatformActorId actor, CancellationToken ct)
        {
            DeclinedOffers.Add(entryId);
            return Task.FromResult(true);
        }
        public Task<FlowOS.Web.Booking.StudentQueuedEntryDto?> GetMyQueueEntryAsync(Guid slotId, PlatformActorId actor, CancellationToken ct) => Task.FromResult(MyQueueEntry);
        public Task<bool> LeaveMyQueueAsync(Guid entryId, PlatformActorId actor, CancellationToken ct)
        {
            if (LeaveQueueThrows) throw new InvalidOperationException("db down");
            LeftQueues.Add(entryId);
            return Task.FromResult(true);
        }
        // #6978 — what the guarded join-link read answers, and how often it was asked.
        public FlowOS.Web.Booking.OnlineJoinResult OnlineJoin { get; set; } = FlowOS.Web.Booking.OnlineJoinResult.NotAvailable;
        public int OnlineJoinCalls { get; private set; }
        // #7368 / #7376 — how often the dock key's server step (record the join, then open) ran.
        public int JoinCommandCalls { get; private set; }
        // #7376 (D17-O6) — what the host's room-count read answers.
        public FlowOS.Web.Booking.OnlineRoomView? OnlineRoom { get; set; }
        public Task<FlowOS.Web.Booking.OnlineRoomView?> GetOnlineRoomAsync(Guid slotId, PlatformActorId actor, CancellationToken ct) =>
            Task.FromResult(OnlineRoom);
        public Task<FlowOS.Web.Booking.OnlineJoinResult> JoinOnlineAsync(Guid slotId, PlatformActorId actor, CancellationToken ct)
        {
            JoinCommandCalls++;
            return Task.FromResult(OnlineJoin);
        }
        public Task<FlowOS.Web.Booking.OnlineJoinResult> GetOnlineJoinAsync(Guid slotId, PlatformActorId actor, CancellationToken ct)
        {
            OnlineJoinCalls++;
            return Task.FromResult(OnlineJoin);
        }
        // #5569 — what RegisterAsync answers, and what the step passed it. `Booked` is the default because
        // it is what every test written before this issue assumed; a test about the pay-now path sets
        // BookedPaymentDue and then asserts the pay step opened.
        public RegisterOutcome RegisterResult { get; set; } = RegisterOutcome.Booked;
        public BookingPayTiming? RegisteredTiming { get; private set; }
        // #5569 — the studio's pay flow for this class. `Choice` (Optional policy, priced class, provider
        // connected) is the default because it is the arrangement every pay-timing assertion in this file
        // was written against — before the flow was consulted at all, the step offered both money options
        // unconditionally, which is precisely what Choice means.
        public BookingPayFlow PayFlow { get; set; } = BookingPayFlow.Choice;
        // #5569 — the booking that comes into existence WHEN RegisterAsync succeeds. A fixture that simply
        // seeds `myBooking` cannot express the pay-now path: a viewer who already holds a booking is
        // offered «Скасувати»/«Перенести», not «Записатися», so the step under test is unreachable. Null
        // by default, so every test written before this one keeps its own before/after shape.
        public Guid? BookingIdAfterRegister { get; set; }
        // #3402
        public BookingPaymentState? PaymentState { get; set; }
        public OnlineCheckoutResult? Checkout { get; set; }
        public bool PaymentInitiated { get; private set; }
        // #3408 — the studio's provider credential can refuse at the moment the key is pressed, which no
        // dock-key gate can predict from the aggregate.
        public string? CheckoutRefusal { get; set; }
        public long? TrialDiscountedPriceKopecks { get; set; }
        public bool HoldsNonCoveringMembership { get; set; }
        public Task<bool> HoldsNonCoveringMembershipAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken ct)
            => Task.FromResult(HoldsNonCoveringMembership);
        // #8251 — the host's «Скасувати» step: what it sent, and the refusal the domain may answer instead.
        public List<(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? Tenant, Guid SlotId, string Reason)> CancelledClasses { get; } = [];
        public string? CancelClassRefusal { get; set; }
        // #10302 — the paid bookings the cancel step lists, and the outcomes it sent.
        public List<FlowOS.Web.Scheduling.PaidBookingForCancel> PaidBookings { get; } = [];
        public IReadOnlyDictionary<Guid, FlowOS.Modules.Booking.Domain.Entities.ClassCancelOutcome>? SentOutcomes { get; private set; }
        public List<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId?> PaidBookingReads { get; } = [];
        public Task<IReadOnlyList<FlowOS.Web.Scheduling.PaidBookingForCancel>> GetPaidBookingsForCancelAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenantId, Guid slotId, CancellationToken ct)
        {
            PaidBookingReads.Add(tenantId);
            return Task.FromResult<IReadOnlyList<FlowOS.Web.Scheduling.PaidBookingForCancel>>(PaidBookings.ToList());
        }
        // #8251 (EventOwnerDraft) — «Відкрити запис»: the draft becomes an open class, as the handler would make it.
        public List<(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? Tenant, Guid SlotId)> OpenedClasses { get; } = [];
        public Task OpenClassAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenantId, PlatformActorId actorId, Guid slotId, CancellationToken ct)
        {
            OpenedClasses.Add((tenantId, slotId));
            _model = _model! with { Status = "BookingOpen" };
            return Task.CompletedTask;
        }
        public Task CancelClassAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenantId, PlatformActorId actorId, Guid slotId, string reasonCode, IReadOnlyDictionary<Guid, FlowOS.Modules.Booking.Domain.Entities.ClassCancelOutcome>? outcomes, CancellationToken ct)
        {
            if (CancelClassRefusal is { } refusal)
                throw new InvalidOperationException(refusal);
            CancelledClasses.Add((tenantId, slotId, reasonCode));
            SentOutcomes = outcomes;
            _model = _model! with { Status = "Cancelled" };
            return Task.CompletedTask;
        }

        public FakeEventDetailClient(
            EventDetailViewModel? model, Guid? myBooking = null, bool hasMembership = false, bool trialEligible = false,
            bool myBookingIsTrial = false, bool hasCalendarConflict = false, bool trialIsDiscounted = false)
        {
            _model = model; _myBooking = myBooking; _hasMembership = hasMembership; _trialEligible = trialEligible;
            _myBookingIsTrial = myBookingIsTrial; _hasCalendarConflict = hasCalendarConflict; _trialIsDiscounted = trialIsDiscounted;
        }
        /// <summary>Test hook (#6184): the fake advances its own capacity fields after `n` calls to
        /// GetAsync, so a test can assert the caller re-fetched rather than trusting a stale in-memory
        /// count.</summary>
        public (int AfterCall, EventDetailViewModel Model)? AdvanceModelAfterCall { get; set; }

        public Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken ct)
        {
            GetAsyncCallCount++;
            if (AdvanceModelAfterCall is { } advance && GetAsyncCallCount == advance.AfterCall)
                _model = advance.Model;
            return Task.FromResult(_model);
        }
        public Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, BookingPayTiming timing, CancellationToken ct)
        {
            Registered = true;
            RegisteredTiming = timing;
            return Task.FromResult(RegisterResult);
        }
        // #7377 — the viewer's own mode on a hybrid class, and what a change of it answers.
        public FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode? MyMode { get; set; }
        public AttendanceChangeOutcome ChangeResult { get; set; } = AttendanceChangeOutcome.Changed;
        public List<FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode> ChangeCalls { get; } = [];
        public Task<FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode?> GetMyAttendanceModeAsync(Guid slotId, PlatformActorId actor, CancellationToken ct)
            => Task.FromResult(MyMode);
        public Task<AttendanceChangeOutcome> ChangeMyAttendanceModeAsync(Guid slotId, PlatformActorId actor, FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode mode, CancellationToken ct)
        {
            ChangeCalls.Add(mode);
            if (ChangeResult == AttendanceChangeOutcome.Changed)
                MyMode = mode;
            return Task.FromResult(ChangeResult);
        }

        // #7377 — the student's choice on a hybrid class; null is none was offered.
        public FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode? RegisteredMode { get; private set; }
        public Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, BookingPayTiming timing, FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode? attendanceMode, CancellationToken ct)
        {
            RegisteredMode = attendanceMode;
            return RegisterAsync(slotId, actor, timing, ct);
        }
        public Task<BookingPayFlow> GetBookingPayFlowAsync(Guid slotId, CancellationToken ct)
            => Task.FromResult(PayFlow);
        // #6668 — the payee is a seeded DEMO space: the resolver has already dropped «зараз», this is what lets the
        // surface say why.
        public bool DemoSpace { get; set; }
        public Task<bool> IsDemoSpaceAsync(Guid slotId, CancellationToken ct) => Task.FromResult(DemoSpace);
        public Task<RegisterOutcome> JoinWaitlistAsync(Guid slotId, PlatformActorId actor, CancellationToken ct)
            => Task.FromResult(RegisterOutcome.Waitlisted);
        // #6523 — GetTrialEligibilityAsync below mirrors the real client's own RequireTenantId guard: a venue-less slot has no
        // trial, and a fake that answered benignly regardless of TenantId could never catch LoadAsync calling it unconditionally.
        // #7479 — GetMyBookingIdAsync no longer throws for one: a person's own actor booking of a slot with no studio is found.
        public Task<Guid?> GetMyBookingIdAsync(Guid slotId, PlatformActorId actor, CancellationToken ct) =>
            Task.FromResult(Registered && BookingIdAfterRegister is { } booked ? booked : _myBooking);
        public Func<bool> BookingByActor { get; set; } = () => false;
        public Func<bool> BookingMovedLate { get; set; } = () => false;
        public Task<bool> IsMyBookingMovedLateAsync(Guid slotId, PlatformActorId actor, CancellationToken ct) => Task.FromResult(BookingMovedLate());
        public Task<bool> IsMyBookingActorKeyedAsync(Guid bookingId, PlatformActorId actor, CancellationToken ct) => Task.FromResult(BookingByActor());
        public Task<FlowOS.Web.Booking.TrialEligibility> GetTrialEligibilityAsync(Guid slotId, PlatformActorId actor, CancellationToken ct) =>
            _model?.TenantId is null
                ? throw new InvalidOperationException("booking.venue_less_slot_not_yet_bookable")
                : Task.FromResult(new FlowOS.Web.Booking.TrialEligibility(_trialEligible, false, _trialEligible && _trialIsDiscounted, _trialEligible && _trialIsDiscounted ? TrialDiscountedPriceKopecks : null));
        public Task<(bool IsTrial, bool IsDiscounted)> IsMyBookingTrialAsync(Guid slotId, Guid bookingId, PlatformActorId actor, CancellationToken ct) =>
            Task.FromResult((_myBookingIsTrial, _myBookingIsTrial && _trialIsDiscounted));
        public List<(Guid BookingId, string ReasonCode)> CancelCalls { get; } = [];
        public bool CancelThrows { get; set; }
        public LeaderReplacedOffer? LeaderOffer { get; set; }
        public List<Guid> LeaderCancelCalls { get; } = [];
        public Task<LeaderReplacedOffer?> GetLeaderReplacedOfferAsync(Guid slotId, Guid bookingId, CancellationToken ct) => Task.FromResult(LeaderOffer);
        public Task<CancelOutcome> CancelBecauseLeaderReplacedAsync(Guid slotId, Guid bookingId, CancellationToken ct)
        {
            LeaderCancelCalls.Add(bookingId);
            return Task.FromResult(CancelOutcome.Cancelled);
        }
        public Task<CancelOutcome> CancelAsync(Guid slotId, Guid bookingId, string reasonCode, CancellationToken ct)
        {
            CancelCalls.Add((bookingId, reasonCode));
            return CancelThrows ? throw new InvalidOperationException("booking.cancel_failed") : Task.FromResult(CancelOutcome.Cancelled);
        }
        public Task<bool> HasUsableMembershipAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken ct)
            => Task.FromResult(_hasMembership);
        // #11747 — the reads answered before `PaymentState` takes over: the window in which the booking's order is not provisioned yet.
        public Queue<BookingPaymentState?> PaymentStateReads { get; } = new();

        public int PaymentStateReadCount { get; private set; }

        // #11747 — runs on a read before it answers (its number, from 1): a test holds one open or makes it fail.
        public Func<int, Task>? OnPaymentStateRead { get; set; }

        public async Task<BookingPaymentState?> GetBookingPaymentStateAsync(Guid slotId, Guid bookingId, CancellationToken ct)
        {
            var number = ++PaymentStateReadCount;
            if (OnPaymentStateRead is { } hook)
                await hook(number);

            return PaymentStateReads.Count > 0 ? PaymentStateReads.Dequeue() : PaymentState;
        }

        public Task<OnlineCheckoutResult?> InitiateBookingPaymentAsync(
            Guid slotId, Guid bookingId, PlatformActorId actor, string callbackUrl, string monobankWebHookUrl,
            string returnUrl, CancellationToken ct)
        {
            PaymentInitiated = true;
            if (CheckoutRefusal is not null)
                throw new InvalidOperationException(CheckoutRefusal);
            return Task.FromResult(Checkout);
        }
        // #11046 — the acquirer the payer chose (null when the sheet offered no choice).
        public FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider? ChosenProvider { get; private set; }
        public string? ReturnUrl { get; private set; }
        public Task<OnlineCheckoutResult?> InitiateBookingPaymentAsync(
            Guid slotId, Guid bookingId, PlatformActorId actor, string callbackUrl, string monobankWebHookUrl,
            string returnUrl, FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider? provider, CancellationToken ct)
        {
            ChosenProvider = provider;
            ReturnUrl = returnUrl;
            return InitiateBookingPaymentAsync(slotId, bookingId, actor, callbackUrl, monobankWebHookUrl, returnUrl, ct);
        }
        // #4776 — the fake still exposes a plain bool at its constructor (every call site only cares whether
        // a conflict exists), converted here to the nullable DTO the real interface now returns; the actual
        // busy-window values don't matter to these tests, only whether the banner renders at all.
        public Task<OnlineCheckoutResult?> InitiateGuestBookingPaymentAsync(string token, string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken ct)
            => Task.FromResult<OnlineCheckoutResult?>(null);
        public Task<FlowOS.Web.Practitioner.PractitionerCalendarConflictDto?> GetCalendarConflictAsync(Guid slotId, PlatformActorId instructorActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct)
            => Task.FromResult(_hasCalendarConflict
                ? new FlowOS.Web.Practitioner.PractitionerCalendarConflictDto(slotId, null, string.Empty, startUtc, endUtc, startUtc, endUtc)
                : null);
    }

    // #2276
    private sealed class FakeAttendanceAdminClient : FlowOS.Web.Attendance.IAttendanceAdminClient
    {
        public FlowOS.Web.Attendance.OpenOccurrenceResultKind NextResult { get; set; } = FlowOS.Web.Attendance.OpenOccurrenceResultKind.Opened;
        public int OpenCalls { get; private set; }

        // DEC-147 (#6362) — who may conduct; true keeps every pre-existing host test on the path it always
        // took (the component additionally requires the active Host facet or being the class's teacher).
        public bool MayConduct { get; set; } = true;
        public List<Guid> MayConductAskedFor { get; } = [];

        public Task<bool> ActsAsHostAsync(Guid tenantId, Guid slotId, Guid actorId, CancellationToken ct) => Task.FromResult(false);

        public Task<bool> MayConductAsync(Guid? tenantId, Guid slotId, Guid actorId, CancellationToken ct)
        {
            MayConductAskedFor.Add(actorId);
            return Task.FromResult(MayConduct);
        }

        public Task<FlowOS.Web.Attendance.OpenOccurrenceResult> OpenOccurrenceForSlotAsync(Guid tenantId, Guid slotId, Guid hostActorId, CancellationToken ct)
        {
            OpenCalls++;
            return Task.FromResult(NextResult switch
            {
                FlowOS.Web.Attendance.OpenOccurrenceResultKind.AlreadyOpen => FlowOS.Web.Attendance.OpenOccurrenceResult.AlreadyOpen(),
                FlowOS.Web.Attendance.OpenOccurrenceResultKind.SlotNotFound => FlowOS.Web.Attendance.OpenOccurrenceResult.SlotNotFound(),
                _ => FlowOS.Web.Attendance.OpenOccurrenceResult.Opened(Guid.NewGuid()),
            });
        }

        // #2277
        public FlowOS.Web.Attendance.SealOccurrenceResultKind NextSealResult { get; set; } = FlowOS.Web.Attendance.SealOccurrenceResultKind.Sealed;
        public int SealCalls { get; private set; }

        public Task<FlowOS.Web.Attendance.SealOccurrenceResult> SealOccurrenceForSlotAsync(Guid? tenantId, Guid slotId, Guid sealedByActorId, CancellationToken ct)
        {
            SealCalls++;
            return Task.FromResult(NextSealResult switch
            {
                FlowOS.Web.Attendance.SealOccurrenceResultKind.AlreadySealed => FlowOS.Web.Attendance.SealOccurrenceResult.AlreadySealed(),
                FlowOS.Web.Attendance.SealOccurrenceResultKind.NotOpen => FlowOS.Web.Attendance.SealOccurrenceResult.NotOpen(),
                FlowOS.Web.Attendance.SealOccurrenceResultKind.HasPendingParts => FlowOS.Web.Attendance.SealOccurrenceResult.HasPendingParts(),
                _ => FlowOS.Web.Attendance.SealOccurrenceResult.Sealed(),
            });
        }

        // #2278 — class-conduct roster sheet.
        public FlowOS.Web.Attendance.RosterDto NextRoster { get; set; } =
            new(FlowOS.Web.Attendance.RosterStateKind.NotOpen, null, [], []);
        public int GetRosterCalls { get; private set; }
        public FlowOS.Web.Attendance.RosterActionResult NextActionResult { get; set; } = FlowOS.Web.Attendance.RosterActionResult.Success();
        public int RecordStudentPresentCalls { get; private set; }
        public int RecordTeacherPresentCalls { get; private set; }
        public int RecordPartNotFulfilledCalls { get; private set; }

        public Task<FlowOS.Web.Attendance.RosterDto> GetRosterForSlotAsync(Guid? tenantId, Guid slotId, CancellationToken ct, Guid? viewerActorId = null)
        {
            GetRosterCalls++;
            return Task.FromResult(NextRoster);
        }

        // #6494 — settable per-slot status, so a test can put a slot Sealed (or Closing, which must NOT
        // behave like Sealed — the closing window is roster reconciliation and stays offered) without a
        // full roster load.
        public Dictionary<Guid, FlowOS.Modules.Attendance.Domain.ValueObjects.OccurrenceStatus> OccurrenceStatuses { get; } = [];

        public Task<IReadOnlyDictionary<Guid, FlowOS.Modules.Attendance.Domain.ValueObjects.OccurrenceStatus>> GetOccurrenceStatusesForSlotsAsync(
            Guid? tenantId, IReadOnlyCollection<Guid> slotIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<Guid, FlowOS.Modules.Attendance.Domain.ValueObjects.OccurrenceStatus>>(
                OccurrenceStatuses
                    .Where(kv => slotIds.Contains(kv.Key))
                    .ToDictionary(kv => kv.Key, kv => kv.Value));

        public Task<FlowOS.Web.Attendance.RosterActionResult> RecordStudentPresentAsync(Guid? tenantId, Guid occurrenceId, Guid studentActorId, Guid recordedByActorId, CancellationToken ct)
        {
            RecordStudentPresentCalls++;
            return Task.FromResult(NextActionResult);
        }

        public Task<FlowOS.Web.Attendance.RosterActionResult> RecordTeacherPresentAsync(Guid? tenantId, Guid occurrenceId, Guid teacherActorId, Guid recordedByActorId, CancellationToken ct)
        {
            RecordTeacherPresentCalls++;
            return Task.FromResult(NextActionResult);
        }

        public int MarkAllPresentCalls { get; private set; }

        public FlowOS.Web.Attendance.MarkAllPresentResult NextMarkAllResult { get; set; } = FlowOS.Web.Attendance.MarkAllPresentResult.Success(0);

        public Task<FlowOS.Web.Attendance.MarkAllPresentResult> MarkAllStudentsPresentAsync(Guid? tenantId, Guid occurrenceId, Guid recordedByActorId, CancellationToken ct)
        {
            MarkAllPresentCalls++;
            return Task.FromResult(NextMarkAllResult);
        }

        public int ConfirmOwnPresenceCalls { get; private set; }
        public int DeclineOwnPresenceCalls { get; private set; }

        public Task<FlowOS.Web.Attendance.RosterActionResult> ConfirmOwnPresenceAsync(Guid? tenantId, Guid occurrenceId, Guid actorId, CancellationToken ct)
        {
            ConfirmOwnPresenceCalls++;
            return Task.FromResult(NextActionResult);
        }

        public Task<FlowOS.Web.Attendance.RosterActionResult> DeclineOwnPresenceAsync(Guid? tenantId, Guid occurrenceId, Guid actorId, CancellationToken ct)
        {
            DeclineOwnPresenceCalls++;
            return Task.FromResult(NextActionResult);
        }

        public Task<FlowOS.Web.Attendance.RosterActionResult> RecordPartNotFulfilledAsync(Guid? tenantId, Guid occurrenceId, FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole role, Guid? subjectActorId, DateTimeOffset scheduledStartUtc, Guid recordedByActorId, CancellationToken ct)
        {
            RecordPartNotFulfilledCalls++;
            return Task.FromResult(NextActionResult);
        }

        // #3932 — walk-ins.
        public List<FlowOS.Web.Attendance.WalkInCandidateDto> NextCandidates { get; } = [];
        public List<Guid> AddedWalkIns { get; } = [];
        public List<Guid> RemovedWalkIns { get; } = [];
        // The exclusion set the surface passed on the LAST search — the only place the "do not offer
        // someone already on this roster" rule is observable from outside the component.
        public IReadOnlyCollection<Guid> LastExcludedActorIds { get; private set; } = [];
        public string? LastSearchTerm { get; private set; }

        public Task<FlowOS.Web.Attendance.RosterActionResult> AddWalkInAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid recordedByActorId, CancellationToken ct)
        {
            AddedWalkIns.Add(studentActorId);
            return Task.FromResult(NextActionResult);
        }

        public int RetractCalls { get; private set; }
        public List<(string Call, Guid Student, bool? Present)> AfterSealCalls { get; } = [];
        public Task<FlowOS.Web.Attendance.RosterActionResult> RemoveWalkInAfterSealAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid byActorId, CancellationToken ct)
        {
            AfterSealCalls.Add(("remove", studentActorId, null));
            return Task.FromResult(FlowOS.Web.Attendance.RosterActionResult.Success());
        }
        public Task<FlowOS.Web.Attendance.RosterActionResult> AddWalkInAfterSealAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid byActorId, CancellationToken ct, Guid? membershipId = null)
        {
            AfterSealCalls.Add(("add", studentActorId, null));
            return Task.FromResult(FlowOS.Web.Attendance.RosterActionResult.Success());
        }
        public Task<FlowOS.Web.Attendance.RosterActionResult> CorrectPresenceAfterSealAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, bool present, Guid byActorId, CancellationToken ct)
        {
            AfterSealCalls.Add(("flip", studentActorId, present));
            return Task.FromResult(FlowOS.Web.Attendance.RosterActionResult.Success());
        }
        public Task<FlowOS.Web.Attendance.RosterActionResult> RetractPresenceAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid ruledByActorId, CancellationToken ct)
        {
            RetractCalls++;
            return Task.FromResult(FlowOS.Web.Attendance.RosterActionResult.Success());
        }
        public Task<FlowOS.Web.Attendance.RosterActionResult> RemoveWalkInAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid removedByActorId, CancellationToken ct)
        {
            RemovedWalkIns.Add(studentActorId);
            return Task.FromResult(NextActionResult);
        }

        public Task<IReadOnlyList<FlowOS.Web.Attendance.WalkInCandidateDto>> SearchWalkInCandidatesAsync(Guid tenantId, string searchTerm, IReadOnlyCollection<Guid> excludeActorIds, CancellationToken ct)
        {
            LastSearchTerm = searchTerm;
            LastExcludedActorIds = excludeActorIds;
            return Task.FromResult<IReadOnlyList<FlowOS.Web.Attendance.WalkInCandidateDto>>(NextCandidates);
        }

        // #6365 — anonymous visitor walk-in.
        public List<string?> AddedAnonymousVisitors { get; } = [];
        public FlowOS.Web.Attendance.AnonymousVisitorResult NextAnonymousVisitorResult { get; set; } =
            FlowOS.Web.Attendance.AnonymousVisitorResult.Success(Guid.NewGuid(), "Гість", Guid.NewGuid());

        public Task<FlowOS.Web.Attendance.AnonymousVisitorResult> AddAnonymousVisitorWalkInAsync(Guid tenantId, Guid occurrenceId, string? displayLabel, Guid recordedByActorId, CancellationToken ct)
        {
            AddedAnonymousVisitors.Add(displayLabel);
            return Task.FromResult(NextAnonymousVisitorResult);
        }
    }

    // #2278 — the class-conduct roster sheet, replacing #2276/#2277's two dock-key stopgap with one
    // entry point.
    [Fact]
    public void Host_OwnTenantClass_SeesConductClassKey()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        ActivateHostFacet();
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Run the class"));
    }

    // #7376 (D17-O6) — «Іде зараз · онлайн»: the host's three numbers above the roster, and «Відкрити кімнату» on the dock.
    [Fact]
    public async Task Host_OnARunningOnlineClass_SeesTheThreeNumbersAndOpensTheRoomFromTheDock()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var activated = stepScroll.SetupVoid("activate", _ => true);
        activated.SetVoidResult();
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var begun = DateTimeOffset.UtcNow.AddMinutes(-10);
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", begun, begun.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null, Format: "Online"),
            onlineJoin: new FlowOS.Web.Booking.OnlineJoinResult(
                FlowOS.Web.Booking.OnlineJoinState.Revealed, FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(OnlineRoom)),
            onlineRoom: new FlowOS.Web.Booking.OnlineRoomView(InRoom: 2, Booked: 3));
        ActivateHostFacet();
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Run the class"));
        Assert.Empty(cut.FindAll(".ev-room"));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Run the class").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ev-room")));
        Assert.Equal("Happening now · online", cut.Find(".ev-room-title").TextContent);
        Assert.Equal(["2", "3", "1"], cut.FindAll(".ev-room-n").Select(n => n.TextContent).ToArray());
        Assert.Equal(["in the room", "booked", "not yet"], cut.FindAll(".ev-room-l").Select(n => n.TextContent).ToArray());
        Assert.DoesNotContain(OnlineRoom, cut.Find(".ev-room").InnerHtml);
        Assert.Contains(dock.AllKeys(), k => k.Label == "Open the room");

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Open the room").OnClick.InvokeAsync());

        Assert.Equal(1, _fake!.JoinCommandCalls);
        Assert.Single(activated.Invocations);
    }

    // The control: an in-person class's roster draws no room block and no «Open the room» key, whatever the read would say.
    [Fact]
    public async Task Host_OnAnInPersonClass_SeesNoRoomBlockAndNoOpenRoomKey()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var begun = DateTimeOffset.UtcNow.AddMinutes(-10);
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", begun, begun.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null),
            onlineRoom: new FlowOS.Web.Booking.OnlineRoomView(InRoom: 2, Booked: 3));
        ActivateHostFacet();
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Run the class"));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Run the class").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-step")));
        Assert.Empty(cut.FindAll(".ev-room"));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Open the room");
    }

    [Fact]
    public void NonHost_DoesNotSeeConductClassKey()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Run the class");
    }

    [Fact]
    public void HostOfOtherTenant_DoesNotSeeConductClassKey()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), Guid.NewGuid()))))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Run the class");
    }

    // #6494 — a SEALED occurrence has nothing left to conduct: the top-level dock key must read
    // «Проведено» (en test culture: "Conducted") and go inactive, rather than keep offering «Провести
    // заняття» for a class the host already finished. Before this fix the key never asked whether the
    // occurrence was sealed at all, so it stayed offered and enabled forever.
    [Fact]
    public void Host_SealedClass_HasNoConductKey_AndTheDockIsWriteAndDuplicate()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.OccurrenceStatuses[id] = FlowOS.Modules.Attendance.Domain.ValueObjects.OccurrenceStatus.Sealed;

        ActivateHostFacet();
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        // #8251 (EventOwnerPast) — the board's dock of a finished class is «Розсилка · Дублювати»: no permanently disabled «Проведено», and no key that would reopen a sealed roster.
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Duplicate"));
        Assert.Equal(["Broadcast", "Duplicate"], dock.AllKeys().Select(k => k.Label));
    }

    // The Closing window is roster reconciliation, not a finished class — GetRosterForSlotAsync's own
    // mapping keeps it RosterStateKind.Open, so the top-level key must keep offering entry, not switch to
    // «Проведено» the way Sealed does. This is what tells the two candidate root causes from #6494 apart.
    [Fact]
    public void Host_ClosingClass_StillSeesConductClassKey_Active()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.OccurrenceStatuses[id] = FlowOS.Modules.Attendance.Domain.ValueObjects.OccurrenceStatus.Closing;

        ActivateHostFacet();
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Run the class"));
        var key = dock.AllKeys().First(k => k.Label == "Run the class");
        Assert.True(key.Enabled);
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Conducted");
    }

    // A host's own-class controls (edit, conduct) now require the Host facet to be ACTIVE, not merely held
    // (#2762) — the same person viewing the same class while wearing the Student hat is a booker, not the
    // owner. These tests are the host acting as host, so they activate the facet, which the real shell does
    // when a host is on a host route.
    private void ActivateHostFacet() => ViewAs(AppFacet.Host);

    private IRenderedComponent<EventDetail> OpenConductSheet(Guid id, Guid tenantId, Guid? viewerActor = null)
    {
        ActivateHostFacet();
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(viewerActor ?? Guid.NewGuid(), tenantId))))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Run the class"));
        var key = dock.AllKeys().First(k => k.Label == "Run the class");
        cut.InvokeAsync(() => key.OnClick.InvokeAsync());
        return cut;
    }

    [Fact]
    // #2488 — THERE IS NO «START THE CLASS» CEREMONY. A class that was not cancelled has already happened
    // (owner ruling), so asking the host to confirm it is asking them to confirm what the system knows.
    // Opening the roster opens the occurrence, and the prompt that used to stand in the way is gone.
    public async Task Conduct_NoStartCeremony_OpeningTheRosterOpensTheOccurrenceItself()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextResult = FlowOS.Web.Attendance.OpenOccurrenceResultKind.Opened;
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.NotOpen, null, [], []);

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Equal(1, _attendanceClient.OpenCalls));
        Assert.True(_attendanceClient.GetRosterCalls >= 2);  // read, open, re-read
        Assert.DoesNotContain("Start the class", cut.Markup);
        Assert.DoesNotContain("hasn't started yet", cut.Markup);
        await Task.CompletedTask;
    }

    // The roster is not offered on a class that has NOT BEGUN — there is nothing to record about a class
    // that has not happened, and offering it there is the ceremony one step removed (#2488).
    [Fact]
    public void Conduct_KeyIsAbsent_BeforeTheClassBegins()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var future = DateTimeOffset.UtcNow.AddDays(2);
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", future, future.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));

        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Run the class");
    }

    [Fact]
    public void ConductSheet_Open_ShowsRosterRows_APendingStudentIsAnOffSwitch_TheHostsPresentPartHasNone()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        var occurrenceId = Guid.NewGuid();
        var studentActorId = Guid.NewGuid();
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, occurrenceId,
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Host, null, "Ви (організатор)", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Present),
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, studentActorId, "Марта Дорошенко", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending),
        ], []);

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Contains("Марта Дорошенко", cut.Markup));
        Assert.Contains("Ви (організатор)", cut.Markup);
        // The Present host part (someone else's word, nothing pending) carries no switch; the Pending student's is a switch that is off and live.
        // #2557 — these roster action labels are localized now; English under the invariant test culture.
        Assert.Empty(cut.FindAll(".wcl-row--host .flow-switch"));
        var studentSwitch = Assert.Single(cut.FindAll(".wcl-row:not(.wcl-row--host) .flow-switch"));
        Assert.Equal("false", studentSwitch.GetAttribute("aria-checked"));
        Assert.False(studentSwitch.HasAttribute("disabled"));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Present") || b.TextContent.Contains("No-show"));
    }

    // #8237 — an occurrence opened by the clock or by the teacher lays the HOST's part Pending. The host used to have no way to answer for it (no buttons on the Host row), so the
    // part stayed Pending, the seal was refused and every host met «Не всі учасники підтверджені». The host's OWN row answers for it — by self-attestation, not by ruling:
    // since «Хто прийшов» is the only list, the answer is the organizer's switch (ON when the step opens) and the class's «Завершити» writes it.
    [Fact]
    public async Task ConductSheet_TheHostsOwnPendingRow_IsAnOnSwitch_AndConfirmsThroughTheirOwnWord()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var hostActor = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Host, hostActor, "Олена", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending),
        ], []);

        var cut = OpenConductSheet(id, tenantId, hostActor);

        var hostSwitch = cut.WaitForElement(".wcl-row--host .flow-switch");
        Assert.Equal("true", hostSwitch.GetAttribute("aria-checked"));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Present") || b.TextContent.Contains("No-show"));
        Assert.Equal(0, _attendanceClient.ConfirmOwnPresenceCalls);
        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Finish the class").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(1, _attendanceClient.ConfirmOwnPresenceCalls));
        Assert.Equal(0, _attendanceClient.RecordTeacherPresentCalls);
        Assert.Equal(0, _attendanceClient.DeclineOwnPresenceCalls);
    }

    [Fact]
    public async Task ConductSheet_TheHostsOwnPendingRow_SwitchedOffIsTheirOwnDeclaration()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var hostActor = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Host, hostActor, "Олена", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending),
        ], []);

        var cut = OpenConductSheet(id, tenantId, hostActor);

        var hostSwitch = cut.WaitForElement(".wcl-row--host .flow-switch");
        await cut.InvokeAsync(() => hostSwitch.Click());
        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find(".wcl-row--host .flow-switch").GetAttribute("aria-checked")));
        Assert.Equal(0, _attendanceClient.DeclineOwnPresenceCalls);
        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Finish the class").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(1, _attendanceClient.DeclineOwnPresenceCalls));
        Assert.Equal(0, _attendanceClient.ConfirmOwnPresenceCalls);
    }

    // The teacher's own part is not on the sheet — only students and the organizer are — so it keeps its two buttons, and a student beside it does not have them.
    [Fact]
    public async Task ConductSheet_ThePendingTeacherRow_KeepsPresentAndNoShow_WhileTheStudentBesideItIsOnlyASwitch()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        var teacherActor = Guid.NewGuid();
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Teacher, teacherActor, "Ірина Вчитель", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending),
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, Guid.NewGuid(), "Марта Дорошенко", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending, PartId: Guid.NewGuid()),
        ], []);

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Contains("Ірина Вчитель", cut.Markup));
        var teacherRow = Assert.Single(cut.FindAll(".ev-roster-row"));
        Assert.Equal(["Present", "No-show"], ButtonsIn(teacherRow));
        Assert.Empty(cut.FindAll(".wcl-row .ev-roster-btn"));
        Assert.Single(cut.FindAll(".wcl-row .flow-switch"));

        await cut.InvokeAsync(() => teacherRow.QuerySelectorAll("button").First(b => b.TextContent.Trim() == "Present").Click());
        cut.WaitForAssertion(() => Assert.Equal(1, _attendanceClient.RecordTeacherPresentCalls));
        Assert.Equal(0, _attendanceClient.RecordStudentPresentCalls);
    }

    // The control: someone ELSE'S Pending Host row (a teacher conducting sees the host by name) carries no buttons — the host's word is the host's.
    [Fact]
    public void ConductSheet_AnotherPersonsPendingHostRow_CarriesNoButtons()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Host, Guid.NewGuid(), "Олена", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending),
        ], []);

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Contains("Олена", cut.Markup));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Present") || b.TextContent.Contains("No-show"));
    }

    // ── #3932 (#3241 slice c) — walk-ins ────────────────────────────────────────────────────────────
    //
    // What these guard, and why the guard has to be at THIS layer: the domain half of walk-ins shipped
    // green in #3242/#3254/#3256 and was reachable by nobody. `CommitKind.WalkIn` was produced nowhere in
    // src/, this roster built its student rows from confirmed bookings only, and `RemoveWalkInPartHandler`
    // had no DI registration and no caller. Every one of those facts is invisible to a domain unit test —
    // all four of `RemoveWalkInPart`'s tests passed throughout — so the tests that can fail on it are the
    // ones that drive the surface.

    // «Хто прийшов» is the only list of students, and it fixes a class that is over — never deletes from one that is open (a Present walk-in is switched off,
    // which retracts it in place). So «Без запису» and «Прибрати» are the sheet's correction state: DEC-390, behind the same door as the edit key.
    private IRenderedComponent<EventDetail> OpenSealedClassForCorrection(params FlowOS.Web.Attendance.RosterRowDto[] rows)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.AttendanceSealedRosterCorrection));
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Sealed, Guid.NewGuid(), rows, [], CorrectionWindowEndsAt: WindowOpenUntil);

        var cut = OpenConductSheet(id, tenantId);
        cut.WaitForAssertion(() => Assert.Contains(rows[0].DisplayName, cut.Markup));
        return cut;
    }

    private async Task PressEditAsync(IRenderedComponent<EventDetail> cut)
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Edit").OnClick.InvokeAsync());
    }

    private static FlowOS.Web.Attendance.RosterRowDto PresentStudent(string name, Guid? actor = null,
        FlowOS.Modules.Attendance.Domain.ValueObjects.CommitKind kind = FlowOS.Modules.Attendance.Domain.ValueObjects.CommitKind.Booked,
        bool selfAttested = false, bool ownPaymentRequested = false)
        => new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, actor ?? Guid.NewGuid(), name,
            FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Present, kind, selfAttested, PartId: Guid.NewGuid(), OwnPaymentRequested: ownPaymentRequested);

    private const FlowOS.Modules.Attendance.Domain.ValueObjects.CommitKind WalkInKind = FlowOS.Modules.Attendance.Domain.ValueObjects.CommitKind.WalkIn;

    // The row. Control: a BOOKED student alongside, because the assertions below are about what
    // distinguishes a walk-in FROM her — «the badge appears» would pass on a roster that stamped every row
    // with it, which is precisely the defect shape #3126's own test was written to avoid.
    [Fact]
    public async Task ConductSheet_WalkInRow_CarriesTheNoBookingBadge_AndTheRemoveKeyIsHersAlone()
    {
        var cut = OpenSealedClassForCorrection(
            PresentStudent("Марта Дорошенко"),
            PresentStudent("Оксана Лисенко", kind: WalkInKind));
        // Reading the list of a class that is over draws neither the badge nor the key: both are the correction's.
        Assert.Empty(cut.FindAll(".wcl-tag"));
        Assert.Empty(cut.FindAll(".wcl-act--remove"));

        await PressEditAsync(cut);

        // English under the invariant test culture (#2557).
        var badge = Assert.Single(cut.FindAll(".wcl-tag"));
        Assert.Equal("No booking", badge.TextContent.Trim());
        // The badge is on HER row and not on the booked student's — one occurrence, not two.
        Assert.Contains("Оксана Лисенко", badge.ParentElement!.TextContent);
        // «Прибрати» is offered on a walk-in row and NOWHERE else: the aggregate refuses any other part
        // (act.only_walk_in_removable), and the booked row above is the control that proves the key is
        // gated rather than simply present.
        var remove = Assert.Single(cut.FindAll(".wcl-act--remove"));
        Assert.Equal("Remove", remove.TextContent.Trim());
        Assert.Contains("Оксана Лисенко", remove.ParentElement!.TextContent);
        // The booked row is offered the flip instead — the remove key is not a re-labelled one.
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("No-show"));
    }

    // Removal reaches the handler that had no caller at all, keyed by the ACTOR id of the row tapped.
    [Fact]
    public async Task ConductSheet_RemoveWalkIn_CallsTheHandlerWithThatRowsActor_AndReloadsTheRoster()
    {
        var walkInActorId = Guid.NewGuid();
        var cut = OpenSealedClassForCorrection(
            PresentStudent("Марта Дорошенко"),
            PresentStudent("Оксана Лисенко", walkInActorId, WalkInKind));
        await PressEditAsync(cut);

        var before = _attendanceClient.GetRosterCalls;
        await cut.InvokeAsync(() => cut.Find(".wcl-act--remove").Click());

        Assert.Equal(("remove", walkInActorId, (bool?)null), Assert.Single(_attendanceClient.AfterSealCalls));
        // The list must re-read: a hard-delete the surface does not reflect leaves the host looking at a
        // row that no longer exists, with a «Прибрати» key that will now be refused.
        Assert.True(_attendanceClient.GetRosterCalls > before);
    }

    // A SEALED act is not editable (EnsureOpen). The domain refuses both operations, so neither may be
    // offered — the #2520 shape: a row offering an action the aggregate will throw on.
    [Fact]
    public void ConductSheet_Sealed_OffersNeitherAddNorRemove()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Sealed, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, Guid.NewGuid(), "Оксана Лисенко",
                FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Present,
                FlowOS.Modules.Attendance.Domain.ValueObjects.CommitKind.WalkIn),
        ], []);

        var cut = OpenConductSheet(id, tenantId);

        // The control: the walk-in row itself still renders, so "no buttons" cannot pass by the roster
        // having failed to load at all.
        cut.WaitForAssertion(() => Assert.Contains("Оксана Лисенко", cut.Markup));
        Assert.Single(cut.FindAll(".wcl-row"));
        Assert.All(cut.FindAll(".wcl-row .flow-switch"), sw => Assert.True(sw.HasAttribute("disabled")));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Trim() == "Remove");
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Walk-in"));
    }

    // The picker: it must not offer someone the occurrence already holds a part for. The aggregate would
    // refuse a subject in another role (act.subject_already_holds_role) and silently no-op an existing
    // student — either way the host taps a name and nothing they can see happens.
    [Fact]
    public async Task ConductSheet_AddWalkIn_ExcludesEveryoneAlreadyOnTheRoster_AndRecordsTheTappedActor()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        var seatedActorId = Guid.NewGuid();
        var newcomerActorId = Guid.NewGuid();
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, seatedActorId, "Марта Дорошенко",
                FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Present),
        ], []);
        _attendanceClient.NextCandidates.Add(new(newcomerActorId, "Оксана Лисенко"));

        var cut = OpenConductSheet(id, tenantId);
        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("button"), b => b.TextContent.Contains("Walk-in")));
        await cut.InvokeAsync(() => cut.FindAll("button").First(b => b.TextContent.Contains("Walk-in")).Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.ev-walkin-field")));
        await cut.InvokeAsync(() => cut.Find("input.ev-walkin-field").Input("лис"));

        cut.WaitForAssertion(() => Assert.Contains("Оксана Лисенко", cut.Markup));
        Assert.Equal("лис", _attendanceClient.LastSearchTerm);
        Assert.Contains(seatedActorId, _attendanceClient.LastExcludedActorIds);

        // Find and Click in ONE InvokeAsync: the debounced search re-renders between them otherwise, and
        // the handler the click carries is already gone (UnknownEventHandlerIdException). Reproduced 3 of
        // 5 runs before this — a flake in the test, not in the surface.
        await cut.InvokeAsync(() => cut.Find("button.ev-walkin-row").Click());

        cut.WaitForAssertion(() => Assert.Single(_attendanceClient.AddedWalkIns));
        Assert.Equal(newcomerActorId, _attendanceClient.AddedWalkIns[0]);
    }

    // #8780 (AttendAddPractitioner) — a practitioner's class in a hall has no client list: the picker and the guest door are gone and
    // the phone line is the only way in. The control is the studio's class, which keeps all three.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task ConductSheet_OffersOnlyThePhoneDoor_OnAPractitionersClassInAHall(bool practitionersClassInTheHall, int expectedDoors)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(), [], [],
            PractitionerClassInHall: practitionersClassInTheHall);

        var cut = OpenConductSheet(id, tenantId);

        // D52-X38: the doors are behind the header key «+ Без запису», not under the list; a class in a hall has the key too, and only the phone behind it.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-whocame-add")));
        Assert.Empty(cut.FindAll(".ev-phone-line"));
        await cut.InvokeAsync(() => cut.Find(".ev-whocame-add").Click());
        cut.WaitForAssertion(() => Assert.Equal(expectedDoors, cut.FindAll(".ev-phone-line").Count));
        Assert.Equal(!practitionersClassInTheHall, cut.FindAll("input.ev-walkin-field").Count == 1);
    }

    // D52-X38 (board AttendEmpty): a class nobody is registered on keeps the header «Хто прийшов» with «+ Без запису» in it and one quiet line under the organizer's row; no counter «0 з 0».
    // The key is not inside the list, and nothing of the add block is drawn until it is pressed. The first assertion is the control: the header exists, so a missing key cannot be a missing list.
    [Fact]
    public async Task ConductSheet_WithNobodyRegistered_KeepsTheAddKeyInTheHeader_AndTheQuietLine()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 0, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(), [], []);

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wcl-head")));
        var key = Assert.Single(cut.FindAll(".wcl-head .ev-whocame-add"));
        Assert.Equal("+ Walk-in", key.TextContent.Trim());
        Assert.Empty(cut.FindAll(".wcl-list .ev-whocame-add"));
        Assert.Empty(cut.FindAll(".wcl-count"));
        Assert.Contains("Nobody signed up for this class", Assert.Single(cut.FindAll(".wcl-empty")).TextContent);
        Assert.Empty(cut.FindAll(".ev-walkin"));
        Assert.Empty(cut.FindAll(".ev-phone-line"));
        Assert.Empty(cut.FindAll(".ev-walkin-toggle"));

        await cut.InvokeAsync(() => cut.Find(".ev-whocame-add").Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-walkin")));
        Assert.Equal(2, cut.FindAll(".ev-phone-line").Count);
        Assert.Equal("true", cut.Find(".ev-whocame-add").GetAttribute("aria-expanded"));

        await cut.InvokeAsync(() => cut.Find(".ev-whocame-add").Click());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ev-walkin")));
        Assert.Empty(cut.FindAll(".ev-phone-line"));
    }

    // #14173: the add block opens under the whole list, on a phone below the screen and under the dock, so the press brings it into view — once, and only when it opens.
    // A class in a hall has the phone door alone, without the search, and is moved to the same way.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConductSheet_TheAddKey_BringsTheDoorsIntoView(bool practitionersClassInTheHall)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(), [], [],
            PractitionerClassInHall: practitionersClassInTheHall);

        var cut = OpenConductSheet(id, tenantId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-whocame-add")));
        Assert.Empty(_reveal!.Invocations);

        await cut.InvokeAsync(() => cut.Find(".ev-whocame-add").Click());

        cut.WaitForAssertion(() => Assert.Single(_reveal!.Invocations));
        var shown = Assert.IsType<ElementReference>(Assert.Single(_reveal!.Invocations).Arguments[0]);
        Assert.False(string.IsNullOrEmpty(shown.Id));
        Assert.Equal(practitionersClassInTheHall ? 1 : 2, cut.FindAll(".ev-add-doors .ev-phone-line").Count);

        await cut.InvokeAsync(() => cut.Find(".ev-whocame-add").Click());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ev-phone-line")));
        Assert.Single(_reveal!.Invocations);
    }

    // The same key with students on the list: the header carries it beside the counter, the line is gone.
    [Fact]
    public void ConductSheet_WithStudentsOnTheList_DrawsTheCounterAndTheAddKeyInTheHeader_AndNoQuietLine()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var seated = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, seated, "Марта Дорошенко",
                FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Present),
        ], []);

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Contains("Марта Дорошенко", cut.Markup));
        Assert.Single(cut.FindAll(".wcl-head .wcl-count"));
        Assert.Single(cut.FindAll(".wcl-head .ev-whocame-add"));
        Assert.Empty(cut.FindAll(".wcl-empty"));
    }

    // #6365 — from the start the visitor is a walk-in via AddAnonymousVisitorWalkInAsync (conduct-authority
    // checked first, #6376); phase 3 then charges that walk-in's own order, exactly as for a phone-confirmed
    // one (#6362 PR 4b) — the same subject shape, ClassPaymentSubject.WalkIn, reused unchanged.
    [Fact]
    public async Task ConductSheet_VisitorAdd_AttachesAWalkIn_AndOpensPhaseThree()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(), [], []);
        var partId = Guid.NewGuid();
        _attendanceClient.NextAnonymousVisitorResult = FlowOS.Web.Attendance.AnonymousVisitorResult.Success(Guid.NewGuid(), "Гість", partId);
        var pay = new FakeWalkInPaymentClient
        {
            NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasOnlineRail: true),
        };
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => pay);

        // Both doors open behind the header key «+ Без запису» (D52-X38), under the list (#6362/#6365) —
        // the phone line renders first, this one second.
        var cut = OpenConductSheet(id, tenantId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-whocame-add")));
        await cut.InvokeAsync(() => cut.Find(".ev-whocame-add").Click());
        cut.WaitForAssertion(() => Assert.True(cut.FindAll(".ev-phone-line").Count >= 2));
        await cut.InvokeAsync(() => cut.FindAll(".ev-phone-line")[1].Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='va-label']")));
        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Add").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Single(_attendanceClient.AddedAnonymousVisitors));
        Assert.Equal(FlowOS.Web.Attendance.ClassPaymentSubject.WalkIn(partId), pay.RequestedSubject);
        cut.WaitForAssertion(() => Assert.Contains("not paid · 250,00 ₴", cut.Markup));
        await OpenPayMethodAsync(cut);
        Assert.Equal("250,00 ₴", cut.Find("input[name='wi-amount']").GetAttribute("value"));
    }

    // A walk-in who has since vouched for their own presence is NOT removable — corroboration is what
    // wakes the dormant trust edge (#3254/#3089), so deleting it destroys the person's own word. The
    // aggregate refuses it (act.corroborated_walk_in_not_removable); this asserts the key is not offered.
    // Control: an UNcorroborated walk-in alongside, which keeps its key — so "no Remove button" cannot
    // pass by the gate having swallowed both.
    [Fact]
    public async Task ConductSheet_SelfAttestedWalkIn_IsNotRemovable_WhileAnUncorroboratedOneStillIs()
    {
        var cut = OpenSealedClassForCorrection(
            PresentStudent("Оксана Лисенко", kind: WalkInKind, selfAttested: true),
            PresentStudent("Богдан Лисак", kind: WalkInKind, selfAttested: false));

        await PressEditAsync(cut);

        // Both are walk-ins, so both carry the badge — the badge is not what the gate keys on.
        Assert.Equal(2, cut.FindAll(".wcl-tag").Count);
        // Exactly one Remove key: the uncorroborated one's.
        var remove = Assert.Single(cut.FindAll(".wcl-act--remove"));
        Assert.Contains("Богдан Лисак", remove.ParentElement!.TextContent);
    }

    // DEC-148 rule 2 — a walk-in the conductor has asked to pay is not removable either: money may land on its
    // order at any moment (act.walk_in_with_own_payment_not_removable). Same control: an unasked walk-in alongside
    // keeps its key.
    [Fact]
    public async Task ConductSheet_WalkInAskedToPay_IsNotRemovable_WhileAnUnaskedOneStillIs()
    {
        var cut = OpenSealedClassForCorrection(
            PresentStudent("Оксана Лисенко", kind: WalkInKind, ownPaymentRequested: true),
            PresentStudent("Богдан Лисак", kind: WalkInKind));

        await PressEditAsync(cut);

        Assert.Equal(2, cut.FindAll(".wcl-tag").Count);
        var remove = Assert.Single(cut.FindAll(".wcl-act--remove"));
        Assert.Contains("Богдан Лисак", remove.ParentElement!.TextContent);
    }

    // ── #6362 PR 4b — a walk-in's payment from the conduct roster ───────────────────────────────────

    private static FlowOS.Web.Attendance.RosterRowDto WalkInRow(string name, Guid partId, bool requested = false)
        => new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, Guid.NewGuid(), name,
            FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Present,
            FlowOS.Modules.Attendance.Domain.ValueObjects.CommitKind.WalkIn, PartId: partId, OwnPaymentRequested: requested);

    private (IRenderedComponent<EventDetail> Cut, FakeWalkInPaymentClient Pay) ConductWithWalkIns(
        FlowOS.Web.Attendance.WalkInRosterPayments payments, params FlowOS.Web.Attendance.RosterRowDto[] rows)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        var pay = new FakeWalkInPaymentClient { Roster = payments };
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => pay);
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(), rows, []);
        var cut = OpenConductSheet(id, tenantId);
        cut.WaitForAssertion(() => Assert.Contains(rows[0].DisplayName, cut.Markup));
        return (cut, pay);
    }

    private static AngleSharp.Dom.IElement RowOf(IRenderedComponent<EventDetail> cut, string name)
        => cut.FindAll(".wcl-row").Single(r => r.TextContent.Contains(name));

    private static IEnumerable<string> ButtonsIn(AngleSharp.Dom.IElement row)
        => row.QuerySelectorAll("button").Select(b => b.TextContent.Trim());

    // A walk-in whose order still owes money: «250 ₴ не оплачено» with «Прийняти» under the Present row, and no remove key while the class is open — a Present walk-in is
    // switched off instead. The control is the walk-in on the same roster with no order yet: nothing is owed, so no line (no amount is invented).
    [Fact]
    public void Roster_AWalkInWhoOwes_ShowsTheUnpaidLineAndAccept_WhileOneWithNoOrderShowsNone()
    {
        var asked = Guid.NewGuid();
        var unasked = Guid.NewGuid();
        var (cut, _) = ConductWithWalkIns(
            new FlowOS.Web.Attendance.WalkInRosterPayments(true, new Dictionary<Guid, long> { [asked] = 25000 }),
            WalkInRow("Оксана Лисенко", asked, requested: true),
            WalkInRow("Богдан Лисак", unasked));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wcl-owed")));
        var askedRow = RowOf(cut, "Оксана Лисенко");
        Assert.Contains("250,00 ₴", askedRow.QuerySelector(".wcl-owed")!.TextContent);
        Assert.NotNull(askedRow.QuerySelector(".wcl-accept"));
        Assert.Empty(askedRow.QuerySelectorAll(".wcl-act--remove"));
        Assert.Single(askedRow.QuerySelectorAll(".flow-switch"));

        var unaskedRow = RowOf(cut, "Богдан Лисак");
        Assert.Null(unaskedRow.QuerySelector(".wcl-owed"));
        Assert.Null(unaskedRow.QuerySelector(".wcl-accept"));
        Assert.Empty(unaskedRow.QuerySelectorAll(".wcl-act--remove"));
        Assert.Single(unaskedRow.QuerySelectorAll(".flow-switch"));
        Assert.Empty(cut.FindAll(".ev-roster-btn"));
    }

    // Settled: nothing to ask for, so no «Прийняти» — the row carries the paid mark instead.
    [Fact]
    public void Roster_NoPaymentKey_WhenSettled()
    {
        var paid = Guid.NewGuid();
        var (cut, _) = ConductWithWalkIns(
            new FlowOS.Web.Attendance.WalkInRosterPayments(true, new Dictionary<Guid, long> { [paid] = 0 }),
            WalkInRow("Оксана Лисенко", paid, requested: true));

        cut.WaitForAssertion(() => Assert.Contains("Оксана Лисенко", cut.Markup));
        var row = RowOf(cut, "Оксана Лисенко");
        Assert.NotNull(row.QuerySelector(".wcl-paid"));
        Assert.Null(row.QuerySelector(".wcl-accept"));
        Assert.Empty(cut.FindAll(".wcl-owed"));
    }

    // An unpriced class: nothing to ask for and nothing paid either — the row has neither the line nor the mark.
    [Fact]
    public void Roster_NoPaymentKey_WhenTheClassIsFree()
    {
        var part = Guid.NewGuid();
        var (cut, _) = ConductWithWalkIns(
            new FlowOS.Web.Attendance.WalkInRosterPayments(false, new Dictionary<Guid, long> { [part] = 25000 }),
            WalkInRow("Оксана Лисенко", part, requested: true));

        cut.WaitForAssertion(() => Assert.Contains("Оксана Лисенко", cut.Markup));
        Assert.Empty(cut.FindAll(".wcl-owed"));
        Assert.Empty(cut.FindAll(".wcl-accept"));
        Assert.Empty(cut.FindAll(".wcl-paid"));
    }

    // Switching a Present walk-in off rules it absent IN PLACE (HostResolvePresence) — never RecordPartNotFulfilled,
    // which would lay a second part beside the Present one.
    [Fact]
    public async Task Roster_SwitchingOffAPresentWalkIn_RetractsInPlace()
    {
        var asked = Guid.NewGuid();
        var (cut, _) = ConductWithWalkIns(
            new FlowOS.Web.Attendance.WalkInRosterPayments(true, new Dictionary<Guid, long> { [asked] = 25000 }),
            WalkInRow("Оксана Лисенко", asked, requested: true));

        var presenceSwitch = RowOf(cut, "Оксана Лисенко").QuerySelector(".flow-switch")!;
        Assert.Equal("true", presenceSwitch.GetAttribute("aria-checked"));
        await cut.InvokeAsync(() => presenceSwitch.Click());

        cut.WaitForAssertion(() => Assert.Equal(1, _attendanceClient.RetractCalls));
        Assert.Equal(0, _attendanceClient.RecordPartNotFulfilledCalls);
    }

    // «Прийняти оплату» of ONE booking of this class — the door the host's «Потребує дії» row opens (EventDetailIntent.AcceptPayment, OpenBookingPaymentAsync): the same phase 3 the
    // roster's «Оплата» key used to open, straight to the ways. The sheet's own «Прийняти» records cash for what is owed and opens no step, so the pay step is reached through this door.
    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, Guid Booking) AcceptPaymentThroughTheFeed(FakeWalkInPaymentClient pay)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var booking = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => pay);
        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps
                .Add(p => p.SlotId, id).Add(p => p.AsPage, true)
                .Add(p => p.Intent, EventDetailIntent.AcceptPayment)
                .Add(p => p.IntentBookingId, booking)));
        return (cut, booking);
    }

    // Phase 3 from «Прийняти оплату», priced class, an online rail: the amount prefilled with what the order owes, and the dock
    // carries «QR для оплати» and «Готівкою». The QR, for monobank, is the shared plate with the link beside it.
    [Fact]
    public async Task Payment_OnAPricedClass_OffersTheQr_AndShowsThePlate()
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasOnlineRail: true);
        pay.NextCheckout = new FlowOS.Web.Attendance.WalkInCheckout(
            new FlowOS.Modules.Payments.Application.Commands.OnlineCheckoutResult(
                FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.mbnk.biz/abc"),
            FlowOS.Web.Presentation.QrCodeSvg.Encode("https://pay.mbnk.biz/abc"));

        var (cut, booking) = AcceptPaymentThroughTheFeed(pay);

        cut.WaitForAssertion(() => Assert.Equal("250,00 ₴", cut.Find("input[name='wi-amount']").GetAttribute("value")));
        Assert.Equal(FlowOS.Web.Attendance.ClassPaymentSubject.Booking(booking), pay.RequestedSubject);
        // #8251 (PayOnSite) — «Прийняти оплату» of a booking goes straight to the ways: the ways are rows, QR is pre-chosen when the studio has a rail, and «Далі» runs it.
        Assert.False(PayMethodRow(cut, "Cash").HasAttribute("disabled"));
        Assert.Equal("true", PayMethodRow(cut, "QR monobank").GetAttribute("aria-checked"));

        await PressPayNextAsync(cut);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("svg.flow-qr-code")));
        Assert.Equal("https://pay.mbnk.biz/abc", cut.Find(".ev-qr-link").GetAttribute("href"));
        Assert.Equal(25000, pay.CheckoutAmount);
    }

    // No online rail: no «QR для оплати» at all (a key must not offer what it cannot do) — «Готівкою» remains.
    [Fact]
    public async Task Payment_WithoutAnOnlineRail_OffersCashOnly()
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasOnlineRail: false);

        var (cut, _) = AcceptPaymentThroughTheFeed(pay);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));
        Assert.False(PayMethodRow(cut, "Cash").HasAttribute("disabled"));
        Assert.True(PayMethodRow(cut, "QR monobank").HasAttribute("disabled"));
        // Nothing is pre-chosen when the studio has no rail (cash is never the default), so «Далі» waits for a choice.
        Assert.DoesNotContain(PayMethodRows(cut), b => b.GetAttribute("aria-checked") == "true");
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.False(dock.AllKeys().Single(k => k.Label == "Next").Enabled);
    }

    // An open attempt is resumed, not re-minted: no amount field (it could only disagree with the attempt), and no
    // «Готівкою» (cash on top of a checkout that can still settle would over-settle the order).
    [Fact]
    public async Task Payment_WithACheckoutOpen_ResumesIt_AndOffersNoCash()
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasOnlineRail: true, CheckoutOpen: true);

        var (cut, _) = AcceptPaymentThroughTheFeed(pay);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Next" && k.Enabled));
        Assert.True(PayMethodRow(cut, "Cash").HasAttribute("disabled"));
        Assert.False(PayMethodRow(cut, "QR monobank").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll("input[name='wi-amount']"));
    }

    // DEC-150 (#6396) — the rest can always be taken at the desk again: after a partial payment of either kind the step
    // still offers «Готівкою», and no longer sends the rest to QR. The control is the same order with a checkout open,
    // which offers no cash — the attempt can still settle.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Payment_CashIsOffered_AfterAPartialPayment_UnlessACheckoutIsOpen(bool checkoutOpen)
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(
            FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 12500, HasOnlineRail: true, CheckoutOpen: checkoutOpen);

        var (cut, _) = AcceptPaymentThroughTheFeed(pay);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));
        Assert.False(PayMethodRow(cut, "QR monobank").HasAttribute("disabled"));
        Assert.Equal(!checkoutOpen, !PayMethodRow(cut, "Cash").HasAttribute("disabled"));
        Assert.DoesNotContain("The rest can be paid by QR.", cut.Markup);
    }

    // DEC-260 D23-K7, board PayOnSiteCashOff — with «приймаємо готівку» off the «Готівка» row is there but disabled, and says why.
    [Fact]
    public async Task Payment_CashIsNotOffered_WhenTheSpaceDoesNotTakeCash()
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(
            FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 12500, HasOnlineRail: true, CashAccepted: false);

        var (cut, _) = AcceptPaymentThroughTheFeed(pay);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));
        Assert.False(PayMethodRow(cut, "QR monobank").HasAttribute("disabled"));
        Assert.True(PayMethodRow(cut, "Cash").HasAttribute("disabled"));
        Assert.Contains("this space does not take cash", PayMethodRow(cut, "Cash").TextContent);
    }

    [Fact]
    public async Task Payment_CoveredByAMembership_SaysSo_AndAsksForNothing()
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Covered);

        var (cut, _) = AcceptPaymentThroughTheFeed(pay);

        cut.WaitForAssertion(() => Assert.Contains("A membership covers this class", cut.Markup));
        Assert.Empty(cut.FindAll("input[name='wi-amount']"));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label is "Payment QR" or "Cash");
    }

    // A higher amount is refused by the order; the step says it in words, not as a raw code.
    [Fact]
    public async Task Payment_TooMuch_IsRefusedInWords()
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasOnlineRail: true);
        pay.NextCheckout = new FlowOS.Web.Attendance.WalkInCheckout(null, null, "payment.amount_exceeds_outstanding");
        var (cut, _) = AcceptPaymentThroughTheFeed(pay);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='wi-amount']")));

        cut.Find("input[name='wi-amount']").Change("300");
        await PressPayNextAsync(cut);

        cut.WaitForAssertion(() => Assert.Contains("more than is still owed", cut.Find(".ev-phone-error").TextContent));
        Assert.Equal(30000, pay.CheckoutAmount);
    }

    // #6424 — «Tap-to-Phone» monobank desk charge. Gated on HasTerminalRail (same rule «Payment QR» already
    // follows for HasOnlineRail: no key for what the tenant cannot do, #5014/#5175).
    [Fact]
    public async Task Payment_OnAPricedClass_WithATerminalRail_OffersTerminal_AndOpensTheDeeplink()
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasTerminalRail: true);
        var paymentId = Guid.NewGuid();
        pay.NextTerminalCharge = new FlowOS.Web.Attendance.WalkInTerminalCharge(paymentId, "intent://terminal.mono.bank/payment/start?id=abc");

        var (cut, _) = AcceptPaymentThroughTheFeed(pay);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));
        Assert.False(PayMethodRow(cut, "Terminal").HasAttribute("disabled"));

        await ChoosePayMethodAsync(cut, "Terminal");
        await PressPayNextAsync(cut);

        cut.WaitForAssertion(() => Assert.Equal("intent://terminal.mono.bank/payment/start?id=abc", cut.Find(".ev-qr-link").GetAttribute("href")));
        Assert.Equal(25000, pay.TerminalChargeAmount);
        // No accept/method-chooser key while it waits (#6436's own reasoning) — «Готово» stands alone.
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label is "Terminal" or "Cash" or "Payment QR");
    }

    [Fact]
    public async Task Payment_WithoutATerminalRail_OffersNoTerminalKey()
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasTerminalRail: false);

        var (cut, _) = AcceptPaymentThroughTheFeed(pay);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));
        Assert.False(PayMethodRow(cut, "Cash").HasAttribute("disabled"));
        // #8251 (PayOnSite) — the board draws the terminal row inactive, «скоро · Tap to Phone», when the studio has no terminal rail.
        Assert.True(PayMethodRow(cut, "Terminal").HasAttribute("disabled"));
        Assert.Contains("soon", PayMethodRow(cut, "Terminal").TextContent);
    }

    // #11727 (D52-X49, PayOnSiteRented) — a renter without a terminal of their own is shown no terminal row at all, not «скоро»; with one, the row is theirs.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Payment_OfAPractitionersMoney_DrawsTheTerminalRow_OnlyWithTheirOwnRail(bool ownRail)
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(
            FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasTerminalRail: ownRail, PractitionerPayee: true);

        var (cut, _) = AcceptPaymentThroughTheFeed(pay);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));
        Assert.Equal(ownRail, PayMethodRows(cut).Any(row => row.TextContent.Contains("Terminal")));
        Assert.Equal(ownRail ? 3 : 2, PayMethodRows(cut).Count);
    }

    // Same guard «Готівкою» already has: a checkout open against the order can still settle, so a second
    // attempt at once is the double-charge risk both share (canon: TerminalChargeSheet).
    [Fact]
    public async Task Payment_WithACheckoutOpen_OffersNoTerminalKey()
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(
            FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasTerminalRail: true, CheckoutOpen: true);

        var (cut, _) = AcceptPaymentThroughTheFeed(pay);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));
        Assert.True(PayMethodRow(cut, "Terminal").HasAttribute("disabled"));
    }

    // #6424 — the in-flight state's own bounded poll. CheckTerminalChargeStatusAsync is the internal,
    // directly-invokable tick (InternalsVisibleTo, mirrors PaymentDetail's #6441 CheckLiveStatusAsync).
    [Fact]
    public async Task TerminalPoll_DetectsSettlement_ClosesTheWaitingState()
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasTerminalRail: true);
        var paymentId = Guid.NewGuid();
        pay.NextTerminalCharge = new FlowOS.Web.Attendance.WalkInTerminalCharge(paymentId, "intent://terminal.mono.bank/payment/start?id=abc");
        var (cut, _) = AcceptPaymentThroughTheFeed(pay);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));
        await ChoosePayMethodAsync(cut, "Terminal");
        await PressPayNextAsync(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-qr-link")));
        pay.TerminalStatusSequence.Enqueue("Completed");
        var detail = cut.FindComponent<FlowOS.Web.Components.Shared.EventDetail>();

        var stop = await cut.InvokeAsync(() => detail.Instance.CheckTerminalChargeStatusAsync(Guid.NewGuid(), paymentId, PlatformActorId.New(), CancellationToken.None));

        Assert.True(stop);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ev-qr-link")));
        cut.WaitForAssertion(() => Assert.Contains("Paid", cut.Find(".ev-phone-done").TextContent));
    }

    // A declined charge returns to the method chooser — retry is just tapping «Terminal» again (DEC-151
    // point 5 handles the stale-attempt replace server-side, no client-side special case).
    [Fact]
    public async Task TerminalPoll_DetectsDecline_ReturnsToTheMethodChooser()
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasTerminalRail: true);
        var paymentId = Guid.NewGuid();
        pay.NextTerminalCharge = new FlowOS.Web.Attendance.WalkInTerminalCharge(paymentId, "intent://terminal.mono.bank/payment/start?id=abc");
        var (cut, _) = AcceptPaymentThroughTheFeed(pay);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));
        await ChoosePayMethodAsync(cut, "Terminal");
        await PressPayNextAsync(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-qr-link")));
        pay.TerminalStatusSequence.Enqueue("Failed");
        var detail = cut.FindComponent<FlowOS.Web.Components.Shared.EventDetail>();

        var stop = await cut.InvokeAsync(() => detail.Instance.CheckTerminalChargeStatusAsync(Guid.NewGuid(), paymentId, PlatformActorId.New(), CancellationToken.None));

        Assert.True(stop);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ev-qr-link")));
        cut.WaitForAssertion(() => Assert.False(PayMethodRow(cut, "Terminal").HasAttribute("disabled")));
        Assert.Contains("bank declined", cut.Find(".ev-phone-error").TextContent);
    }

    // ── #8251 (EventStudentUnpaid) — a booked student who owes: the dock is «Сплатити · Скасувати запис», and «Перенести на інше заняття» is a ROW of the body that opens the step.
    [Fact]
    public async Task BookedStudentWhoOwes_HasPayAndCancelBookingOnTheDock_AndTheMoveIsARowThatOpensTheStep()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid(),
            paymentState: new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: true, HasOutstandingDebt: true));
        UseTransfer([]);

        var cut = RenderAsStudent(id);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == PayKeyLabel));
        Assert.Equal(["Cancel booking", "Reschedule", PayKeyLabel], dock.AllKeys().Select(k => k.Label));   // #10175 — the board renders the main key on the right; D52-E11: the move is the key between
        Assert.Equal(DockKeyKind.Danger, dock.AllKeys().First().Kind);
        Assert.Equal(DockKeyKind.Default, dock.AllKeys()[1].Kind);
        Assert.Equal("swap", dock.AllKeys()[1].IconName);
        Assert.Equal(DockKeyKind.Primary, dock.AllKeys().Last().Kind);
        Assert.Equal("hryvnia", dock.AllKeys().Last().IconName);
        Assert.Empty(cut.FindAll("button.ev-row-link"));   // D52-E11 — the body has no «Перенести на інше заняття» row any more

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Reschedule").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Back"));
        Assert.Contains(cut.FindAll(".ev-step-hint"), h => h.TextContent.Contains("the payment moves with the booking"));   // the hint is said on the first step of the move
        Assert.Empty(cut.FindAll("button.ev-row-link"));
    }

    // D52-X70 (#12332, boards BookedSheetMovedLate, EventMoveOwnLate): a booking the student moved after the deadline returns nothing, though the new class is a week ahead.
    [Fact]
    public async Task ABookingMovedAfterTheDeadline_SaysNoRefund_OnTheSheetAndOnTheMoveStep()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000,
            CancellationWindow: TimeSpan.FromHours(4)), myBooking: Guid.NewGuid());
        _myBookingMovedLate = true;
        UseTransfer([]);

        var cut = RenderAsStudent(id);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Cancel without a refund"));
        var row = cut.Find("[data-testid='esv-cancel']").TextContent;
        Assert.Contains("No refund: the booking was moved after the deadline", row);
        Assert.DoesNotContain("free until", row);

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Reschedule").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("after a move too", cut.Find("[data-testid='ev-move-late']").TextContent));
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(8 * 24, true)]
    public async Task TheMoveStep_SaysTheMoneyIsLost_OnlyPastTheDeadline(int windowHours, bool expected)
    {
        var id = Guid.NewGuid();
        // The class is a week ahead, so a window longer than a week has already closed.
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000,
            CancellationWindow: TimeSpan.FromHours(windowHours)), myBooking: Guid.NewGuid());
        UseTransfer([]);
        var cut = RenderAsStudent(id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Reschedule"));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Reschedule").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-step-hint")));
        Assert.Equal(expected ? 1 : 0, cut.FindAll("[data-testid='ev-move-late']").Count);
    }

    [Theory]
    [InlineData(BookingPaymentMark.Paid, "the payment is not returned")]
    [InlineData(BookingPaymentMark.Membership, "taken from your membership")]
    [InlineData(BookingPaymentMark.None, null)]
    public void TheCancelStepOfABookingMovedLate_NamesNoDeadline(BookingPaymentMark mark, string? expected)
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000,
            CancellationWindow: TimeSpan.FromHours(4)), myBooking: Guid.NewGuid(),
            paymentState: new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: false, HasOutstandingDebt: false, Mark: mark));
        _myBookingMovedLate = true;
        UseTransfer([]);

        var cut = RenderAsStudentWithIntent(id, EventDetailIntent.Cancel);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-confirm-step]")));
        var line = cut.Find(".fcs-consequences").TextContent.Trim();
        Assert.EndsWith("goes to the queue.", line);
        Assert.DoesNotContain("until", line);
        if (expected is null)
            Assert.DoesNotContain("moved", line);
        else
            Assert.Contains(expected, line);
    }

    // #11737 — a booking made as the actor (a class in a rented hall) has nowhere to move: the sheet keeps cancel and pay and offers no «Reschedule».
    [Fact]
    public void BookedStudentOfARentedHallClass_HasPayAndCancel_ButNoReschedule()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid(),
            paymentState: new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: true, HasOutstandingDebt: true));
        _myBookingByActor = true;
        UseTransfer([]);

        var cut = RenderAsStudent(id);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == PayKeyLabel));
        Assert.Equal(["Cancel booking", PayKeyLabel], dock.AllKeys().Select(k => k.Label));
    }

    // #10175 (EventStudentUnpaid, ratified #9418) — a booking that owes draws the top block «Pay by <day time> · 250 ₴» and the line under it, IN PLACE of the «Вартість» row and the «awaiting» pill.
    [Fact]
    public void BookedStudentWhoOwes_WithADeadline_SeesTheOchreBanner_NotThePriceRowOrThePill()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid(),
            paymentState: new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: true, HasOutstandingDebt: true,
                Mark: BookingPaymentMark.AwaitingPayment, PayByUtc: Upcoming.AddDays(-1)));
        UseTransfer([]);

        var cut = RenderAsStudent(id);

        var banner = cut.WaitForElement("[data-testid=ev-unpaid-banner]");
        Assert.Contains("Pay by", banner.TextContent);
        Assert.Contains("250", banner.TextContent);
        Assert.Contains("otherwise the place goes to the queue", banner.TextContent);
        // #10828 layer 7e: the block is the top of the booked sheet, right under the date — not the old head below the rows, where it sat under the dock at 390.
        Assert.Single(cut.FindAll("[data-testid=ev-unpaid-banner]"));
        Assert.Equal("esv-when", banner.PreviousElementSibling?.ClassName);
        Assert.Contains("esv--booked", banner.ParentElement?.ClassName ?? string.Empty);
        Assert.Empty(cut.FindAll(".ev-row--price"));          // the «Вартість» row is not drawn beside it
        Assert.Empty(cut.FindAll(".ev-payment-label"));       // nor the «awaiting» pill
    }

    // The line «otherwise the place goes to the queue» is a claim about a deadline: a booking with none (pay on the spot) says only «Pay · 250 ₴».
    [Fact]
    public void BookedStudentWhoOwes_WithNoDeadline_SeesThePayLineAndNoQueueClaim()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid(),
            paymentState: new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: true, HasOutstandingDebt: true, Mark: BookingPaymentMark.AwaitingPayment));
        UseTransfer([]);

        var cut = RenderAsStudent(id);

        var banner = cut.WaitForElement("[data-testid=ev-unpaid-banner]");
        Assert.Contains("Pay · 250", banner.TextContent);
        Assert.DoesNotContain("queue", banner.TextContent);
        Assert.Empty(cut.FindAll(".ev-unpaid-sub"));
    }

    // The negative half: a booking that owes nothing has no banner (the instrument can say «no»).
    [Fact]
    public void BookedStudentWhoOwesNothing_HasNoUnpaidBanner()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid(),
            paymentState: new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: false, HasOutstandingDebt: false, Mark: BookingPaymentMark.Paid));
        UseTransfer([]);

        var cut = RenderAsStudent(id);

        cut.WaitForElement(".esv-eyebrow--booked");           // the booked sheet is drawn (the positive half)
        Assert.Empty(cut.FindAll("[data-testid=ev-unpaid-banner]"));
    }

    // #12800 (boards EventStudentBookedOnSite, DetailPayOnSite) — a space that takes the money at the place: the booked sheet says where it goes, in the quiet ink, and asks nothing:
    // no ochre «pay by» block, no «pay» key on the dock.
    [Fact]
    public void BookedStudent_OfASpaceThatTakesMoneyAtThePlace_SeesTheQuietLine_AndNoPayKey()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 30000),
            myBooking: Guid.NewGuid(),
            paymentState: new BookingPaymentState(BookingPayFlow.StudioOnly, 30000, CanPay: true, HasOutstandingDebt: true, Mark: BookingPaymentMark.AwaitingPayment));
        UseTransfer([]);

        var cut = RenderAsStudent(id);

        var line = cut.WaitForElement("[data-testid=ev-onsite-banner]");
        Assert.Contains("pay at the place, 300", line.TextContent);
        Assert.Contains("esv-onsite", line.ClassName);
        Assert.Empty(cut.FindAll("[data-testid=ev-unpaid-banner]"));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == PayKeyLabel);
        Assert.Contains(dock.AllKeys(), k => k.Label == "Cancel booking");
    }

    // The negative half: once the space has marked the payment nothing is owed, so the line is gone and the sheet is the paid one.
    [Fact]
    public void BookedStudent_OfASpaceThatTakesMoneyAtThePlace_HasNoLineOnceTheSpaceMarkedIt()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 30000),
            myBooking: Guid.NewGuid(),
            paymentState: new BookingPaymentState(BookingPayFlow.StudioOnly, 30000, CanPay: true, HasOutstandingDebt: false, Mark: BookingPaymentMark.Paid));
        UseTransfer([]);

        var cut = RenderAsStudent(id);

        cut.WaitForElement(".esv-eyebrow--booked");
        Assert.Empty(cut.FindAll("[data-testid=ev-onsite-banner]"));
    }

    // D52-E11 (board EventStudentBooked) — a paid booking: «Save as · Reschedule · Cancel booking», the move between the other two.
    [Fact]
    public void BookedStudentWhoPaid_HasSaveAsRescheduleAndCancelOnTheDock_InThatOrder()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid(),
            paymentState: new BookingPaymentState(BookingPayFlow.Choice, 25000, CanPay: false, HasOutstandingDebt: false, Mark: BookingPaymentMark.Paid));
        UseTransfer([]);

        var cut = RenderAsStudent(id);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Reschedule"));
        var labels = dock.AllKeys().Select(k => k.Label).ToArray();
        Assert.Equal(3, labels.Length);
        Assert.Equal("Reschedule", labels[1]);
        Assert.Equal("Cancel booking", labels[2]);
        Assert.DoesNotContain(PayKeyLabel, labels);
        Assert.Empty(cut.FindAll("button.ev-row-link"));
    }

    [Fact]
    public void BookedStudent_OfAClassThatHasHappened_HasNoMoveRow()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null),
            myBooking: Guid.NewGuid());

        var cut = RenderAsStudent(id);

        // The dock rendered (the positive half), so the absence below is not an unloaded sheet.
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotEmpty(dock.AllKeys()));
        Assert.Empty(cut.FindAll("button.ev-row-link"));
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Reschedule");   // D52-E11 — a move that is not available has no key
    }

    // ── #8251 (AddByPhoneDone / PayQr / PayQrPaid) — the QR step is «Скасувати · Поділитися посиланням»; «Скасувати» returns to the «додана» sheet, which still offers «Прийняти оплату ›».
    private static FakeWalkInPaymentClient APaymentThatCanBeTakenOnline()
    {
        var pay = new FakeWalkInPaymentClient();
        pay.NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 25000, HasOnlineRail: true);
        pay.NextCheckout = new FlowOS.Web.Attendance.WalkInCheckout(
            new FlowOS.Modules.Payments.Application.Commands.OnlineCheckoutResult(
                FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.mbnk.biz/abc"),
            FlowOS.Web.Presentation.QrCodeSvg.Encode("https://pay.mbnk.biz/abc"));
        return pay;
    }

    [Fact]
    public async Task QrStep_DockIsCancelAndShare_AndCancelReturnsToTheAddedSheetThatOffersTheRowAgain()
    {
        var (cut, _) = AcceptPaymentThroughTheFeed(APaymentThatCanBeTakenOnline());
        await PressPayNextAsync(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("svg.flow-qr-code")));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Equal(["Cancel", "Share the link"], dock.AllKeys().Select(k => k.Label));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Cancel").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("svg.flow-qr-code")));
        Assert.Equal(["Done"], dock.AllKeys().Select(k => k.Label));
        Assert.Contains(cut.FindAll("button.ev-row-link"), b => b.TextContent.Contains("Take payment"));
    }

    [Fact]
    public async Task CashIsChosenThenNext_AndTheSheetReturnsToAddedWithNothingLeftToTake()
    {
        var (cut, _) = AcceptPaymentThroughTheFeed(APaymentThatCanBeTakenOnline());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));

        await ChoosePayMethodAsync(cut, "Cash");
        await PressPayNextAsync(cut);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("button.ev-paymethod")));
        Assert.NotEmpty(cut.FindAll(".ev-phone-done"));
        Assert.Empty(cut.FindAll("button.ev-row-link"));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Equal(["Done"], dock.AllKeys().Select(k => k.Label));
    }

    [Fact]
    public async Task PayMethod_NextWaitsForTheAmount_AndCancelFromTheAcceptPaymentDoorLeavesTheStep()
    {
        var (cut, _) = AcceptPaymentThroughTheFeed(APaymentThatCanBeTakenOnline());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ev-paymethod")));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.True(dock.AllKeys().Single(k => k.Label == "Next").Enabled);

        cut.Find("input[name='wi-amount']").Change("");
        cut.WaitForAssertion(() => Assert.False(dock.AllKeys().Single(k => k.Label == "Next").Enabled));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Cancel").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("button.ev-paymethod")));
        Assert.Empty(cut.FindAll("input[name='wi-amount']"));
    }

    private sealed class FakeWalkInPaymentClient : FlowOS.Web.Attendance.IWalkInPaymentClient
    {
        public FlowOS.Web.Attendance.WalkInRosterPayments Roster { get; set; } = FlowOS.Web.Attendance.WalkInRosterPayments.None;
        public FlowOS.Web.Attendance.WalkInPaymentState NextRequest { get; set; } = new(FlowOS.Web.Attendance.WalkInPaymentKind.Free);
        public FlowOS.Web.Attendance.WalkInCheckout NextCheckout { get; set; } = new(null, null, "payment.order_not_found");
        public FlowOS.Web.Attendance.ClassPaymentSubject? RequestedSubject { get; private set; }
        public long? CheckoutAmount { get; private set; }

        public Task<FlowOS.Web.Attendance.WalkInPaymentState> RequestAsync(Guid slotId, FlowOS.Web.Attendance.ClassPaymentSubject subject, PlatformActorId actor, CancellationToken cancellationToken)
        {
            RequestedSubject = subject;
            return Task.FromResult(NextRequest);
        }

        public Task<FlowOS.Web.Attendance.WalkInCheckout> OpenCheckoutAsync(Guid slotId, FlowOS.Web.Attendance.ClassPaymentSubject subject, PlatformActorId actor, long amountKopecks, string baseUrl, CancellationToken cancellationToken, string? description = null)
        {
            CheckoutAmount = amountKopecks;
            return Task.FromResult(NextCheckout);
        }

        public FlowOS.Web.Attendance.ClassPaymentSubject? CashSubject { get; private set; }
        public long? CashAmount { get; private set; }

        public Task<FlowOS.Web.Attendance.WalkInPaymentState> RecordCashAsync(Guid slotId, FlowOS.Web.Attendance.ClassPaymentSubject subject, PlatformActorId actor, long amountKopecks, CancellationToken cancellationToken)
        {
            CashSubject = subject;
            CashAmount = amountKopecks;
            return Task.FromResult(new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Settled));
        }

        // #6424 — the terminal charge's own scripted start result and status-poll sequence, the same
        // dequeue-per-call shape PaymentDetailTests' FakePaymentClient.StatusSequence uses (#6441).
        public FlowOS.Web.Attendance.WalkInTerminalCharge NextTerminalCharge { get; set; } = new(null, null, "payment.order_not_found");
        public long? TerminalChargeAmount { get; private set; }
        public Queue<string?> TerminalStatusSequence { get; } = new();
        public int TerminalStatusCallCount { get; private set; }

        public Task<FlowOS.Web.Attendance.WalkInTerminalCharge> StartTerminalChargeAsync(Guid slotId, FlowOS.Web.Attendance.ClassPaymentSubject subject, PlatformActorId actor, long amountKopecks, string baseUrl, CancellationToken cancellationToken, string? description = null)
        {
            TerminalChargeAmount = amountKopecks;
            return Task.FromResult(NextTerminalCharge);
        }

        public Task<string?> GetTerminalChargeStatusAsync(Guid slotId, Guid paymentId, PlatformActorId actor, CancellationToken cancellationToken)
        {
            TerminalStatusCallCount++;
            return Task.FromResult(TerminalStatusSequence.Count > 0 ? TerminalStatusSequence.Dequeue() : null);
        }

        public Task<FlowOS.Web.Attendance.WalkInRosterPayments> GetRosterAsync(Guid slotId, IReadOnlyList<Guid> walkInPartIds, PlatformActorId conductor, CancellationToken cancellationToken)
            => Task.FromResult(Roster);

        public Task<long?> GetOutstandingAsync(Guid slotId, FlowOS.Web.Attendance.ClassPaymentSubject subject, PlatformActorId actor, CancellationToken cancellationToken)
            => Task.FromResult<long?>(null);
    }

    // The host's own row is laid with a NULL ActorId, so a row-derived exclusion set cannot see them —
    // and a host who is also a client of their own studio would find themselves in their own picker,
    // where the aggregate refuses the tap (act.subject_already_holds_role).
    [Fact]
    public async Task ConductSheet_AddWalkIn_ExcludesTheViewersOwnActor_WhoseRosterRowCarriesNoActorId()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var hostActorId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Host, null, "Ви (організатор)",
                FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Present),
        ], []);
        _attendanceClient.NextCandidates.Add(new(Guid.NewGuid(), "Оксана Лисенко"));

        ActivateHostFacet();
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(HostUser(hostActorId, tenantId))))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Run the class"));
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Run the class").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("button"), b => b.TextContent.Contains("Walk-in")));
        await cut.InvokeAsync(() => cut.FindAll("button").First(b => b.TextContent.Contains("Walk-in")).Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.ev-walkin-field")));
        await cut.InvokeAsync(() => cut.Find("input.ev-walkin-field").Input("лис"));

        cut.WaitForAssertion(() => Assert.NotNull(_attendanceClient.LastSearchTerm));
        Assert.Contains(hostActorId, _attendanceClient.LastExcludedActorIds);
    }

    // A single letter must not search: the term is a prefix of every name in the studio, so the picker
    // would answer with an arbitrary eight of them and read as «these are your options».
    [Fact]
    public async Task ConductSheet_AddWalkIn_DoesNotSearchOnASingleLetter()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(), [], []);

        var cut = OpenConductSheet(id, tenantId);
        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("button"), b => b.TextContent.Contains("Walk-in")));
        await cut.InvokeAsync(() => cut.FindAll("button").First(b => b.TextContent.Contains("Walk-in")).Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.ev-walkin-field")));

        await cut.InvokeAsync(() => cut.Find("input.ev-walkin-field").Input("л"));

        cut.WaitForAssertion(() => Assert.Contains("Type at least two letters", cut.Markup));
        Assert.Null(_attendanceClient.LastSearchTerm);
        // And the rule the picker enforces is STATED, not left to be discovered as a typo.
        Assert.Contains("Only people with an account on the platform", cut.Markup);
    }

    // #3126 — the roster must NAME the people no visit can be drawn for, not count them.
    //
    // The control that makes this test able to fail: a MARKABLE student is rendered alongside, and the
    // assertions below are about what distinguishes the unlinked pair FROM her. Asserting only "the name
    // appears" would pass on a roster that rendered everyone identically, which is the defect.
    [Fact]
    public void ConductSheet_UnlinkedParticipants_AreNamed_AndTheTwoReasonsDoNotReadTheSame()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, Guid.NewGuid(), "Марта Дорошенко", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending),
        ],
        [
            new("Марина Коваль", HoldsUnchargedMembership: true),
            new("Петро Гнатюк", HoldsUnchargedMembership: false),
        ]);

        var cut = OpenConductSheet(id, tenantId);

        // NAMED, not counted.
        cut.WaitForAssertion(() => Assert.Contains("Марина Коваль", cut.Markup));
        Assert.Contains("Петро Гнатюк", cut.Markup);

        // The two must not read the same: one is a visit the studio is owed, the other owes nothing.
        // English under the invariant test culture (#2557).
        Assert.Contains("membership not drawn on", cut.Markup);
        Assert.Contains("no membership", cut.Markup);

        // They hold no participant part, so neither may be offered a mark — while the linked student
        // above still is. Exactly one switch on the sheet: hers; the unlinked rows carry no button at all.
        Assert.Single(cut.FindAll(".flow-switch"));
        Assert.Single(cut.FindAll(".wcl-row .flow-switch"));
        Assert.Empty(cut.FindAll("li.ev-roster-row--unlinked button"));
        Assert.Empty(cut.FindAll("li.ev-roster-row--unlinked .flow-switch"));
    }

    // #3126 review (Zenbook, 2026-07-20) — a booking whose CRM client does not resolve has no name, but
    // must NOT be dropped: the first cut skipped it from both lists, where the count it replaced included
    // it. It gets a named-as-unknown row with its own sub-line. Control: a normal unlinked row alongside,
    // so "the placeholder appears" cannot pass by rendering everyone identically.
    [Fact]
    public void ConductSheet_UnlinkedParticipant_WithNoClientRecord_IsShownAsUnknown_NotDropped()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [],
        [
            new("Петро Гнатюк", HoldsUnchargedMembership: false),
            new(string.Empty, HoldsUnchargedMembership: false, ClientRecordMissing: true),
        ]);

        var cut = OpenConductSheet(id, tenantId);

        // The un-nameable booking gets a placeholder label and its own reason — not silence.
        cut.WaitForAssertion(() => Assert.Contains("Participant without a client record", cut.Markup));
        Assert.Contains("client data not found", cut.Markup);
        // Two unlinked rows rendered — the missing-client one was not dropped.
        Assert.Equal(2, cut.FindAll("li.ev-roster-row--unlinked").Count);
        // Still no mark buttons on either.
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Present") || b.TextContent.Contains("No-show"));
    }

    [Fact]
    public async Task ConductSheet_MarkPresent_CallsRecordStudentPresent()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        var studentActorId = Guid.NewGuid();
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, studentActorId, "Марта Дорошенко", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending),
        ], []);

        var cut = OpenConductSheet(id, tenantId);
        cut.WaitForAssertion(() => Assert.Contains("Марта Дорошенко", cut.Markup));

        var presentSwitch = cut.Find(".wcl-row .flow-switch");
        Assert.Equal("false", presentSwitch.GetAttribute("aria-checked"));
        await cut.InvokeAsync(() => presentSwitch.Click());

        Assert.Equal(1, _attendanceClient.RecordStudentPresentCalls);
    }

    // #4382 — MarkPresentAsync used to discard the RosterActionResult entirely (`_ = await …`), so a
    // rejected mark left the row exactly as it looked before the click, with no notice at all: the host
    // could not tell "it worked" from "it silently did nothing". Control is the passing case above
    // (ConductSheet_MarkPresent_CallsRecordStudentPresent), which shows no notice on success.
    [Fact]
    public async Task ConductSheet_MarkPresent_Failure_ShowsNotice_NotSilence()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        var studentActorId = Guid.NewGuid();
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, studentActorId, "Марта Дорошенко", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending),
        ], []);
        _attendanceClient.NextActionResult = FlowOS.Web.Attendance.RosterActionResult.Failed("act.subject_already_holds_role");

        var cut = OpenConductSheet(id, tenantId);
        cut.WaitForAssertion(() => Assert.Contains("Марта Дорошенко", cut.Markup));

        var presentSwitch = cut.Find(".wcl-row .flow-switch");
        await cut.InvokeAsync(() => presentSwitch.Click());

        Assert.Equal(1, _attendanceClient.RecordStudentPresentCalls);
        cut.WaitForAssertion(() => Assert.Contains("could not be marked present", cut.Markup));
    }

    // #7351 (DEC-211) — «Хто прийшов»: a switch per student, the counter, the dock.
    private (Guid Id, Guid Tenant, Guid Student) WhoCameClass(FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment fulfilment, Guid? bookingId = null)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        var student = Guid.NewGuid();
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, student, "Марта Дорошенко", fulfilment, PartId: Guid.NewGuid(), BookingId: bookingId),
        ], []);
        return (id, tenantId, student);
    }

    // #12719 (boards EventOwnerSoloStarted, EventOwnerSoloPastAttended) — a teacher with no studio conducts their own class, behind Release.Attendance.StudioLessOccurrence.
    private (Guid Id, Guid Owner, Guid Student) StudioLessClass(bool flag)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            flag ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.AttendanceStudioLessOccurrence)
                 : new OffReleaseFlagGate());
        var id = Guid.NewGuid();
        var owner = Guid.NewGuid();
        UseClient(new EventDetailViewModel(
            SlotId: id, Title: "Йога в парку", StartUtc: Start, EndUtc: Start.AddHours(1),
            StudioName: string.Empty, TenantId: null, InstructorDisplayName: string.Empty, InstructorActorId: null,
            Capacity: 8, Booked: 1, Status: "BookingOpen", HallName: null, PriceKopecks: null,
            OwnerActorId: owner));
        var student = Guid.NewGuid();
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, student, "Марта Дорошенко", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending, PartId: Guid.NewGuid()),
        ], []);
        return (id, owner, student);
    }

    private IRenderedComponent<EventDetail> RenderAsOwner(Guid id, Guid owner)
        => Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(StudentUser(owner))))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));

    [Fact]
    public void StudioLess_FlagOn_TheOwnerIsOfferedTheConductKey_AndTheClientIsAskedWithNoTenant()
    {
        var (id, owner, _) = StudioLessClass(true);

        var cut = RenderAsOwner(id, owner);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.True(dock.AllKeys().Any(k => k.Label == "Run the class"), "keys: " + string.Join("|", dock.AllKeys().Select(k => k.Label)) + " asked=" + _attendanceClient.MayConductAskedFor.Count), TimeSpan.FromSeconds(3));
        Assert.Contains(owner, _attendanceClient.MayConductAskedFor);
    }

    [Fact]
    public void StudioLess_TheConductKeyReadsAsOnItsBoard_InUkrainian()
    {
        var original = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("uk");
        try
        {
            var (id, owner, _) = StudioLessClass(true);

            var cut = RenderAsOwner(id, owner);

            var dock = Services.GetRequiredService<ShellDockState>();
            cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Провести заняття"), TimeSpan.FromSeconds(3));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public void StudioLess_FlagOff_TheOwnerIsNotOfferedTheConductKey_AndNothingIsAsked()
    {
        var (id, owner, _) = StudioLessClass(false);

        var cut = RenderAsOwner(id, owner);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys), TimeSpan.FromSeconds(3));
        Assert.DoesNotContain("Detail.LoadError", cut.Markup);
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Run the class");
        Assert.Empty(_attendanceClient.MayConductAskedFor);
    }

    [Fact]
    public void StudioLess_FlagOn_TheRosterOpensWithNoWalkInDoor()
    {
        var (id, owner, _) = StudioLessClass(true);
        var cut = RenderAsOwner(id, owner);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Run the class"));

        cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Run the class").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("Марта Дорошенко", cut.Markup));
        Assert.Empty(cut.FindAll(".ev-whocame-add"));
    }

    [Fact]
    public void StudioLess_AFinishedClassWithAttendance_ShowsWhatCameOfIt_AndThatTheTeacherRanIt()
    {
        var (id, owner, student) = StudioLessClass(true);
        Services.AddScoped<FlowOS.Web.Profile.IPastClassClient>(_ => new FakePastClassClient(
            new FlowOS.Web.Profile.PastClassDto(1, [new FlowOS.Web.Profile.PastClassAttendeeDto(student, "Марта Дорошенко", null)])));

        Services.AddScoped<FlowOS.Web.Booking.IOwnClassRosterClient>(_ => new FakeOwnClassRosterClient(new FlowOS.Web.Booking.ClassRosterView(
            FlowOS.Web.Booking.ClassRosterRole.LeaderAndSpace, 8, 1, 0, 0, 0, 0, null,
            [new FlowOS.Web.Booking.ClassRosterRow(Guid.NewGuid(), student, "Марта Дорошенко", false, "Confirmed", null, FlowOS.Web.Components.Shared.BookingPaymentMark.None, null)], [])));

        var cut = RenderAsOwner(id, owner);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=eov-conducted]")), TimeSpan.FromSeconds(3));
        Assert.Contains("Марта Дорошенко", cut.Markup);
    }

    // DEC-390 (#9161, boards AttendSealed) — the list of a class that is over, behind Release.Attendance.SealedRosterCorrection.
    private static readonly DateTimeOffset WindowOpenUntil = new(2099, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private (Guid Id, Guid Tenant, Guid Fixable, Guid Walkin, Guid Locked) SealedCorrectionClass(bool flag, DateTimeOffset windowEnds)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            flag ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.AttendanceSealedRosterCorrection)
                 : new OffReleaseFlagGate());
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        var (fixable, walkin, locked) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var present = FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Present;
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Sealed, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, fixable, "Анна Шевчук", present, PartId: Guid.NewGuid(), VisitDrawn: true),
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, walkin, "Ірина Мороз", present, FlowOS.Modules.Attendance.Domain.ValueObjects.CommitKind.WalkIn, PartId: Guid.NewGuid()),
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, locked, "Тетяна Гнатюк", present, PartId: Guid.NewGuid(), CorrectionLock: "act.correction_person_answered", VisitDrawn: true),
        ], [], CorrectionWindowEndsAt: windowEnds);
        return (id, tenantId, fixable, walkin, locked);
    }

    [Fact]
    public void SealedCorrection_FlagOff_TheListOfAClassThatIsOverStaysLocked()
    {
        var (id, tenantId, _, _, _) = SealedCorrectionClass(false, WindowOpenUntil);

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Contains("Анна Шевчук", cut.Markup));
        Assert.Empty(cut.FindAll(".wcl-act"));
        Assert.All(cut.FindAll(".flow-switch"), sw => Assert.True(sw.HasAttribute("disabled")));
    }

    [Fact]
    public void SealedCorrection_WindowClosed_TheListStaysLocked_EvenWithTheFlagOn()
    {
        var (id, tenantId, _, _, _) = SealedCorrectionClass(true, new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero));

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Contains("Анна Шевчук", cut.Markup));
        Assert.Empty(cut.FindAll(".wcl-act"));
        Assert.DoesNotContain("can be corrected until", cut.Markup);
    }

    [Fact]
    public async Task SealedCorrection_FlagOn_ReadsFirst_AndOneEditKeyOpensTheKeys_ThatNameTheReasonOfALockedRow()
    {
        var (id, tenantId, _, _, locked) = SealedCorrectionClass(true, WindowOpenUntil);

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Contains("can be corrected until", cut.Find(".ev-notice").TextContent));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Empty(cut.FindAll(".wcl-act"));
        Assert.Equal(["Back", "Edit"], dock.AllKeys().Select(k => k.Label).ToArray());
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Edit").OnClick.InvokeAsync());
        var lockedRow = cut.Find($".wcl-row--lock");
        Assert.Contains("Тетяна Гнатюк", lockedRow.TextContent);
        Assert.Contains("already answered about the class", lockedRow.QuerySelector(".wcl-reason")!.TextContent);
        // DEC-459 — only a row that can still be fixed says its visit goes back: the locked one drew a visit too, and keeps it.
        Assert.Contains("goes back if you take the mark off", Assert.Single(cut.FindAll(".wcl-returns")).TextContent);
        Assert.Empty(lockedRow.QuerySelectorAll(".wcl-returns, .wcl-fix-note"));
        Assert.Contains("goes back to the membership", Assert.Single(cut.FindAll(".wcl-fix-note")).TextContent);
        Assert.True(lockedRow.QuerySelector(".flow-switch")!.HasAttribute("disabled"));
        Assert.Empty(lockedRow.QuerySelectorAll(".wcl-act"));
        Assert.Single(cut.FindAll(".wcl-act--remove"));
        Assert.NotEqual(Guid.Empty, locked);
    }

    [Fact]
    public async Task SealedCorrection_FlagOn_ASwitchFlipsThePresence_AndRemoveTakesTheWalkInOut_AndTheDockAdds()
    {
        var (id, tenantId, fixable, walkin, _) = SealedCorrectionClass(true, WindowOpenUntil);

        var cut = OpenConductSheet(id, tenantId);
        cut.WaitForAssertion(() => Assert.Contains("Анна Шевчук", cut.Markup));
        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Edit").OnClick.InvokeAsync());

        await cut.InvokeAsync(() => cut.Find("[data-part] .flow-switch:not([disabled])").Click());
        Assert.Equal(("flip", fixable, (bool?)false), _attendanceClient.AfterSealCalls.Single());

        await cut.InvokeAsync(() => cut.Find(".wcl-act--remove").Click());
        Assert.Equal(("remove", walkin, (bool?)null), _attendanceClient.AfterSealCalls[1]);

        Assert.Equal(["Back", "Add", "Done"], dock.AllKeys().Select(k => k.Label).ToArray());

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Done").OnClick.InvokeAsync());
        Assert.Empty(cut.FindAll(".wcl-act"));
        Assert.Equal(["Back", "Edit"], dock.AllKeys().Select(k => k.Label).ToArray());
    }

    // DEC-390 item 5: a person is added to a closed list by phone as well — and only that; the anonymous visitor has no account to correct.
    [Fact]
    public async Task SealedCorrection_FlagOn_TheAddDoorsAreTheAccountSearchAndThePhone_NotTheAnonymousVisitor_AndOnlyWhileEditing()
    {
        var (id, tenantId, _, _, _) = SealedCorrectionClass(true, WindowOpenUntil);

        var cut = OpenConductSheet(id, tenantId);
        cut.WaitForAssertion(() => Assert.Contains("Анна Шевчук", cut.Markup));
        Assert.Empty(cut.FindAll(".ev-phone-line"));

        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Edit").OnClick.InvokeAsync());

        var doors = cut.FindAll(".ev-phone-line");
        Assert.Single(doors);
        Assert.Contains("phone", doors[0].InnerHtml, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(cut.FindAll(".ev-walkin-toggle"));
    }

    // The sheet is the only list of students: a student row is a switch, never the old «Присутній» / «Не з'явився» pair. The control is the teacher's own part, which the sheet does not draw.
    [Fact]
    public void WhoCame_AStudentRow_IsASwitch_AndTheOldPresentNoShowButtonsAreOnlyTheTeachersOwnPart()
    {
        var (id, tenantId, _) = WhoCameClass(FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending);
        _attendanceClient.NextRoster = _attendanceClient.NextRoster! with
        {
            Rows = [.. _attendanceClient.NextRoster!.Rows,
                new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Teacher, Guid.NewGuid(), "Ірина Вчитель", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending)],
        };

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Contains("Марта Дорошенко", cut.Markup));
        var studentRow = Assert.Single(cut.FindAll(".wcl-row"));
        Assert.Single(studentRow.QuerySelectorAll("button[role=switch]"));
        Assert.Empty(studentRow.QuerySelectorAll(".ev-roster-btn"));
        Assert.DoesNotContain("Марта Дорошенко", Assert.Single(cut.FindAll(".ev-roster-row")).TextContent);
        Assert.Equal(["Present", "No-show"], ButtonsIn(cut.Find(".ev-roster-row")));
    }

    [Fact]
    public async Task WhoCame_FlagOn_ASwitchMarksThePending_AndTheCounterReadsTheRoster()
    {
        var (id, tenantId, _) = WhoCameClass(FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending);

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Contains("Марта Дорошенко", cut.Markup));
        Assert.Equal("0 of 1", cut.Find(".wcl-count").TextContent.Trim());
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Present"));
        await cut.InvokeAsync(() => cut.Find(".flow-switch").Click());
        Assert.Equal(1, _attendanceClient.RecordStudentPresentCalls);
    }

    [Fact]
    public async Task WhoCame_FlagOn_APresentStudentWhoOwes_ShowsTheAmount_AndAcceptRecordsCashOnTheBooking()
    {
        var booking = Guid.NewGuid();
        var (id, tenantId, _) = WhoCameClass(FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Present, booking);
        var part = _attendanceClient.NextRoster!.Rows[0].PartId;
        var pay = new FakeWalkInPaymentClient { Roster = new FlowOS.Web.Attendance.WalkInRosterPayments(true, new Dictionary<Guid, long> { [part] = 25000 }) };
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => pay);

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Contains("unpaid", cut.Find(".wcl-owed").TextContent));
        await cut.InvokeAsync(() => cut.Find(".wcl-accept").Click());
        Assert.Equal(FlowOS.Web.Attendance.ClassPaymentSubject.Booking(booking), pay.CashSubject);
        Assert.Equal(25000, pay.CashAmount);
    }

    [Fact]
    public void WhoCame_FlagOn_APendingStudentWhoOwes_ShowsNoUnpaidLine_BeforeTheyCame()
    {
        var (id, tenantId, _) = WhoCameClass(FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending, Guid.NewGuid());
        var part = _attendanceClient.NextRoster!.Rows[0].PartId;
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new FakeWalkInPaymentClient
        {
            Roster = new FlowOS.Web.Attendance.WalkInRosterPayments(true, new Dictionary<Guid, long> { [part] = 25000 }),
        });

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Contains("Марта Дорошенко", cut.Markup));
        Assert.Empty(cut.FindAll(".wcl-owed"));
    }

    [Fact]
    public async Task WhoCame_FlagOn_TheDockKeyEveryoneCame_MarksAll_AndDoneLeavesTheSheet()
    {
        var (id, tenantId, _) = WhoCameClass(FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending);

        var cut = OpenConductSheet(id, tenantId);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Everyone came"));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Everyone came").OnClick.InvokeAsync());
        Assert.Equal(1, _attendanceClient.MarkAllPresentCalls);

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Done").OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".wcl")));
    }

    [Fact]
    public async Task WhoCame_FlagOn_Done_SaysMarkedInAToast_AndItsUndoTakesBackTheMarksOfThisVisit()
    {
        var (id, tenantId, first) = WhoCameClass(FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending);
        var second = Guid.NewGuid();
        FlowOS.Web.Attendance.RosterRowDto Row(Guid actor, string name, FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment f)
            => new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, actor, name, f, PartId: Guid.NewGuid());
        var pending = FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending;
        var present = FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Present;
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(), [Row(first, "Марта Дорошенко", pending), Row(second, "Ірина Коваль", pending)], []);

        var cut = OpenConductSheet(id, tenantId);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".flow-switch").Count));

        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(), [Row(first, "Марта Дорошенко", present), Row(second, "Ірина Коваль", pending)], []);
        await cut.InvokeAsync(() => cut.FindAll(".flow-switch")[0].Click());
        cut.WaitForAssertion(() => Assert.Equal("1 of 2", cut.Find(".wcl-count").TextContent.Trim()));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Done").OnClick.InvokeAsync());

        var notices = Services.GetRequiredService<ShellNotices>();
        cut.WaitForAssertion(() => Assert.NotNull(notices.Toast));
        Assert.Equal("Cancel", notices.Toast!.ActionLabel);
        Assert.Equal(0, _attendanceClient.RetractCalls);
        await cut.InvokeAsync(() => notices.Toast!.Undo!());
        Assert.Equal(1, _attendanceClient.RetractCalls);
    }

    [Fact]
    public void WhoCame_FlagOn_EveryoneMarked_TheDockIsTheOneKeyThatSealsTheClass()
    {
        var (id, tenantId, _) = WhoCameClass(FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Present);

        var cut = OpenConductSheet(id, tenantId);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.Contains("Марта Дорошенко", cut.Markup));
        var key = Assert.Single(dock.AllKeys());
        Assert.Equal("Finish the class", key.Label);
        Assert.Equal(DockKeyKind.Primary, key.Kind);
    }

    [Fact]
    public void WhoCame_FlagOn_SomeoneStillPending_TheDockKeepsBackEveryoneCameAndDone()
    {
        var (id, tenantId, _) = WhoCameClass(FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending);

        var cut = OpenConductSheet(id, tenantId);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.Contains("Марта Дорошенко", cut.Markup));
        Assert.Equal(["Back", "Everyone came", "Done"], dock.AllKeys().Select(k => k.Label).ToArray());
    }

    // D52-E12 — the organizer is the first row of «Хто прийшов», its switch ON when the step opens; the counter counts the students only.
    private (Guid Id, Guid Tenant, Guid Host) WhoCameWithHost()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var host = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Host, host, "Олена", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending),
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, Guid.NewGuid(), "Марта Дорошенко", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending, PartId: Guid.NewGuid()),
        ], []);
        return (id, tenantId, host);
    }

    [Fact]
    public void WhoCame_FlagOn_TheOrganizerIsTheFirstRow_SwitchOn_NoButtons_AndTheCounterCountsStudentsOnly()
    {
        var (id, tenantId, host) = WhoCameWithHost();

        var cut = OpenConductSheet(id, tenantId, host);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".flow-switch").Count));
        var first = cut.FindAll(".wcl-row")[0];
        Assert.Equal("host", first.GetAttribute("data-part"));
        Assert.Contains("You", first.TextContent);
        Assert.Contains("organizer", first.TextContent);
        Assert.Equal("true", first.QuerySelector(".flow-switch")!.GetAttribute("aria-checked"));
        Assert.Equal("0 of 1", cut.Find(".wcl-count").TextContent.Trim());
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Present") || b.TextContent.Contains("No-show"));
    }

    [Fact]
    public async Task WhoCame_FlagOn_Done_WritesTheOrganizersSwitch_AndEveryoneCameLeavesItAlone()
    {
        var (id, tenantId, host) = WhoCameWithHost();

        var cut = OpenConductSheet(id, tenantId, host);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Everyone came"));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Everyone came").OnClick.InvokeAsync());
        Assert.Equal(0, _attendanceClient.ConfirmOwnPresenceCalls);
        Assert.Equal(0, _attendanceClient.DeclineOwnPresenceCalls);

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Done").OnClick.InvokeAsync());
        Assert.Equal(1, _attendanceClient.ConfirmOwnPresenceCalls);
        Assert.Equal(0, _attendanceClient.DeclineOwnPresenceCalls);
    }

    [Fact]
    public async Task WhoCame_FlagOn_TheOrganizerSwitchedOff_IsWrittenAsTheirOwnDecline()
    {
        var (id, tenantId, host) = WhoCameWithHost();

        var cut = OpenConductSheet(id, tenantId, host);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".flow-switch").Count));

        await cut.InvokeAsync(() => cut.FindAll(".wcl-row")[0].QuerySelector(".flow-switch")!.Click());
        cut.WaitForAssertion(() => Assert.Equal("false", cut.FindAll(".wcl-row")[0].QuerySelector(".flow-switch")!.GetAttribute("aria-checked")));
        Assert.Equal(0, _attendanceClient.DeclineOwnPresenceCalls);

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Done").OnClick.InvokeAsync());
        Assert.Equal(1, _attendanceClient.DeclineOwnPresenceCalls);
        Assert.Equal(0, _attendanceClient.ConfirmOwnPresenceCalls);
    }

    [Fact]
    public void WhoCame_FlagOn_ATeacherHoldingAnotherPersonsClass_SeesTheOrganizerByNameWithoutASwitch()
    {
        var (id, tenantId, _) = WhoCameWithHost();

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Contains("Олена", cut.Find(".wcl-row--host").TextContent));
        Assert.Contains("organizer", cut.Find(".wcl-row--host").TextContent);
        Assert.Empty(cut.FindAll(".wcl-row--host .flow-switch"));
        Assert.Single(cut.FindAll(".flow-switch"));
    }

    // A student has no «Не з'явився» on the sheet any more (the switch is present or not); the part that is still ruled absent by the host is the teacher's own.
    [Fact]
    public async Task ConductSheet_MarkAbsent_CallsRecordPartNotFulfilled()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        var teacherActorId = Guid.NewGuid();
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Teacher, teacherActorId, "Ірина Вчитель", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending),
        ], []);

        var cut = OpenConductSheet(id, tenantId);
        cut.WaitForAssertion(() => Assert.Contains("Ірина Вчитель", cut.Markup));

        var absentButton = cut.FindAll("button").First(b => b.TextContent.Contains("No-show") && b.ClassName != null && b.ClassName.Contains("ev-roster-btn"));
        await cut.InvokeAsync(() => absentButton.Click());

        Assert.Equal(1, _attendanceClient.RecordPartNotFulfilledCalls);
    }

    private int _bookingChangedCalls;

    // The same sheet as OpenConductSheet, rendered as the EventDetail the feed hosts — so the callback it reports to is observable.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> OpenConductSheetInTheFeed(Guid id, Guid tenantId, Guid? viewerActor = null)
    {
        ActivateHostFacet();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(viewerActor ?? Guid.NewGuid(), tenantId))))
            .AddChildContent<FlowOS.Web.Components.Shared.EventDetail>(cps => cps
                .Add(p => p.SlotId, id).Add(p => p.AsPage, true)
                .Add(p => p.OnBookingChanged, EventCallback.Factory.Create(this, () => _bookingChangedCalls++))));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Run the class"));
        cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Run the class").OnClick.InvokeAsync());
        return cut;
    }

    // #8467 — a mark and a seal close the «mark attendance» item, and the feed behind the sheet re-reads its open actions: the sheet reports
    // the change to its host, as every other booking step in it already does. A failed or refused step changes nothing and reports nothing.
    [Fact]
    public void ConductSheet_AMarkThatSucceeds_TellsTheHostScreenToReReadTheOpenActions()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, Guid.NewGuid(), "Марта Дорошенко", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending),
        ], []);
        var cut = OpenConductSheetInTheFeed(id, tenantId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".wcl-row .flow-switch")));
        var before = _bookingChangedCalls;

        cut.Find(".wcl-row .flow-switch").Click();

        cut.WaitForAssertion(() => Assert.Equal(before + 1, _bookingChangedCalls));
    }

    [Fact]
    public void ConductSheet_AMarkThatFails_DoesNotTellTheHostScreen()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, Guid.NewGuid(), "Марта Дорошенко", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Pending),
        ], []);
        _attendanceClient.NextActionResult = FlowOS.Web.Attendance.RosterActionResult.Success();
        var cut = OpenConductSheetInTheFeed(id, tenantId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".wcl-row .flow-switch")));
        var before = _bookingChangedCalls;
        _attendanceClient.NextActionResult = FlowOS.Web.Attendance.RosterActionResult.Failed("attendance.refused");

        cut.Find(".wcl-row .flow-switch").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, _attendanceClient.RecordStudentPresentCalls));
        Assert.Equal(before, _bookingChangedCalls);
    }

    [Fact]
    public async Task ConductSheet_Seal_Sealed_TellsTheHostScreen_AndPendingPartsDoesNot()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(), [], []);
        var cut = OpenConductSheetInTheFeed(id, tenantId);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Finish the class"));
        var before = _bookingChangedCalls;

        _attendanceClient.NextSealResult = FlowOS.Web.Attendance.SealOccurrenceResultKind.HasPendingParts;
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Finish the class").OnClick.InvokeAsync());
        Assert.Equal(before, _bookingChangedCalls);

        // #10770 — the class stays in the step while parts are pending: the key is still there to finish it.
        Assert.Contains(dock.AllKeys(), k => k.Label == "Finish the class");

        _attendanceClient.NextSealResult = FlowOS.Web.Attendance.SealOccurrenceResultKind.Sealed;
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Finish the class").OnClick.InvokeAsync());
        Assert.Equal(before + 1, _bookingChangedCalls);

        // #10770 — a closed class leaves the step (the owner lands on the finished view, not on the old body's «Заняття закрито» panel): no «Finish the class» key is left.
        cut.WaitForAssertion(() => Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Finish the class"));
    }

    [Fact]
    public async Task ConductSheet_Seal_HasPendingParts_ShowsFriendlyNotice_NotError()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Open, Guid.NewGuid(), [], []);
        _attendanceClient.NextSealResult = FlowOS.Web.Attendance.SealOccurrenceResultKind.HasPendingParts;

        var cut = OpenConductSheet(id, tenantId);

        // #2488 — sealing is the roster step's DOCK confirm now, like every other step's; it is not a
        // button in the body, and the step is not a sheet.
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Finish the class"));
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Finish the class").OnClick.InvokeAsync());

        Assert.Equal(1, _attendanceClient.SealCalls);
        Assert.Contains("Not all participants are confirmed yet", cut.Markup);
    }

    [Fact]
    public void ConductSheet_Sealed_ShowsReadOnlySealedStatus_NoSealButton()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Start, Start.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        _attendanceClient.NextRoster = new(FlowOS.Web.Attendance.RosterStateKind.Sealed, Guid.NewGuid(),
        [
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Host, null, "Ви (організатор)", FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Present),
        ], []);

        var cut = OpenConductSheet(id, tenantId);

        cut.WaitForAssertion(() => Assert.Contains("The class has finished", cut.Markup));
        Assert.DoesNotContain("Finish the class", cut.Markup);
    }

    // #2004 review — every event-dock state keeps a «Назад» so the morphed dock is never a dead end.
    // #4344 — the fixture moved from `Start` (a FIXED 2025 date) to `Upcoming` (now + 7d). This test asserted
    // the Cancel key on a class that the passage of time had quietly turned into a past one, so it was
    // asserting the very defect #4344 fixes: a cancel key on a booking `Booking.Cancel` refuses. A fixture
    // pinned to an absolute date does not stay put relative to `now` — it migrates through every time-gate
    // in the component, silently, and the test keeps passing while its meaning inverts.
    [Fact]
    public void Booked_DockHasCancelBooking_AndTheBoardDrawsNoBack()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null),
            myBooking: Guid.NewGuid());

        // Booked state needs an authenticated actor for the booking lookup to resolve.
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(user)))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Cancel booking" && k.IconName == "cancel");
        // #8251 (EventStudent) — the board draws this dock without «Назад»: the sheet closes by swipe or a tap on the scrim.
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Back");
    }

    // #3683 — the cancel step used to carry a «notify the teacher» checkbox that controlled nothing:
    // CancelAsync never took it, so no notification was ever sent whichever way it was checked, while the
    // outcome message claimed «викладача повідомлено» regardless. The product must not claim a delivery it
    // did not perform, so the toggle is gone and the message names only what actually happened.
    [Fact]
    public async Task CancelStep_HasNoNotifyToggle_AndTheOutcomeNeverClaimsNotification()
    {
        var id = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        // #4344 — `Upcoming`, not `Start`: the cancel STEP is only reachable while the window is open.
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null),
            myBooking: bookingId);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(user)))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Cancel booking").OnClick.InvokeAsync());

        // No notify-teacher control renders at all — the product offers consent only where sending exists.
        Assert.Empty(cut.FindAll(".ev-notify"));
        Assert.DoesNotContain("Notify the teacher", cut.Markup);

        // The key is live at once — the student is asked for no reason (#9045) — and cancelling never claims
        // the teacher was notified. #10945: the key of the step is the key that opened it.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-confirm-step]")));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Cancel booking" && k.Enabled);

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Cancel booking").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("Booking cancelled.", cut.Markup));
        Assert.DoesNotContain("notified", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    // #4344 — «Скасувати» is offered only while Booking.Cancel would still accept it. The key was gated on
    // nothing at all: a student on a class that had already happened was invited to cancel, typed a reason,
    // confirmed, and only then met «Вікно скасування зачинене» — a dead end reached after the work is spent.
    //
    // Three cases, and the FIRST is the control without which the other two are worthless: a test that only
    // asserts absence passes just as happily against a component that renders no keys at all, or whose
    // booking lookup silently returned null. The positive case proves the fixture really is a booked viewer
    // whose dock does carry the key when the rule allows it.
    [Theory]
    // control — comfortably outside the 24h window: the key MUST be there
    [InlineData(72, true, "free until")]
    // inside the window but not yet started — DEC-274 item 2 (#7474): the key stays, worded «без повернення»,
    // and the terms line says when the window closed
    [InlineData(20, true, "no refund")]
    // already happened — the shape reported from staging
    [InlineData(-48, false, null)]
    public void CancelKey_FollowsTheCancellationWindow_AndTheTermsLineStatesIt(
        int hoursFromNow, bool expectKey, string? expectedTerms)
    {
        var id = Guid.NewGuid();
        var start = DateTimeOffset.UtcNow.AddHours(hoursFromNow);
        // #5621 — CancellationWindow is now the studio's own setting rather than a shared constant, so
        // this fixture states the 24h window explicitly to keep testing the same boundary it always did.
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", start, start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(24)),
            myBooking: Guid.NewGuid());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(user)))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        var expectedKeyLabel = hoursFromNow is > 0 and < 24 ? "Cancel without a refund" : "Cancel booking";
        cut.WaitForAssertion(() => Assert.Equal(
            expectKey, dock.AllKeys().Any(k => k.Label == expectedKeyLabel)));
        // D52-X71 (#12339): only the no-refund key carries its own two-line text.
        Assert.Equal(
            expectKey && expectedKeyLabel == "Cancel without a refund",
            dock.AllKeys().Any(k => k.VisibleLabel == "Cancel without\u00a0a\u00a0refund"));

        // #8251 — the board draws a booked student's dock without «Назад»; it stays only where nothing else is offered (a class that has happened), so the dock is never empty.
        // #8251 — «Перенести» is a row of the body now, so a class ahead with the window closed has nothing on the dock but «Назад».
        Assert.Equal(!expectKey, dock.AllKeys().Any(k => k.Label == "Back"));

        // The window is stated ONCE, by the terms line — «free until …» while open, «no longer available» once it has
        // closed — from the same value that gates the key. A class that has begun states neither (the time-state
        // badge already says why). The older «window closed» banner is gone.
        // #7479 — a booked class states it in the «Скасувати» row of its facts (BookedSheet / BookedSheetLate).
        var cancelRow = cut.FindAll("[data-testid='esv-cancel']");
        if (expectedTerms is null)
            Assert.Empty(cancelRow);
        else
            Assert.Contains(expectedTerms, Assert.Single(cancelRow).TextContent);
        Assert.DoesNotContain("Cancellation closes 24 hours before the class starts", cut.Markup, StringComparison.Ordinal);
    }

    private IRenderedComponent<EventDetail> RenderBooked(EventDetailViewModel model)
    {
        UseClient(model, myBooking: Guid.NewGuid());
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(user)))
            .Add(p => p.SlotId, model.SlotId));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='esv']")));
        return cut;
    }

    private IRenderedComponent<EventDetail> RenderBookedWithLeaderOffer(LeaderReplacedOffer? offer)
    {
        var id = Guid.NewGuid();
        var start = Upcoming;
        var model = new EventDetailViewModel(id, "Вечірня віньяса", start, start.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Олена Коваль", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4));
        UseClient(model, myBooking: Guid.NewGuid(), leaderOffer: offer);
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(user)))
            .Add(p => p.SlotId, model.SlotId));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='esv']")));
        return cut;
    }

    // DEC-255 D21-S5 (#7432, board SubstStudent): a booking made before the leader was replaced is told who leads now and who was meant to, that it stays, and gets the one question
    // «Скасувати безкоштовно · Залишитись» in place of the ordinary dock.
    [Fact]
    public void ABookingBeforeALeaderChange_SaysWhoLeadsInsteadOfWhom_AndOffersToStayOrLeaveFree()
    {
        var cut = RenderBookedWithLeaderOffer(new LeaderReplacedOffer("Олена Коваль", "Марія Бондар"));

        var line = cut.Find("[data-testid='ev-leader-replaced']").TextContent;
        Assert.Contains("Олена Коваль", line);
        Assert.Contains("Марія Бондар", line);
        Assert.Equal(["Cancel for free", "Stay"], DockKeys.Select(k => k.Label));
    }

    [Fact]
    public async Task CancelForFree_AsksTheLeaderReplacedCancel_NotTheOrdinaryOne()
    {
        JSInterop.SetupVoid("bringIntoView", _ => true);
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        var cut = RenderBookedWithLeaderOffer(new LeaderReplacedOffer("Олена Коваль", "Марія Бондар"));

        await cut.InvokeAsync(() => DockKeys.Single(k => k.Label == "Cancel for free").OnClick.InvokeAsync());
        Assert.Empty(_fake!.LeaderCancelCalls);   // the key only asks (D52-K1); the confirmation does the cancelling
        cut.WaitForAssertion(() => Assert.Contains("Cancel your booking for free?", cut.Markup));
        await cut.InvokeAsync(() => DockKeys.Single(k => k.Label == "Cancel for free").OnClick.InvokeAsync());

        Assert.Single(_fake!.LeaderCancelCalls);
        Assert.Empty(_fake.CancelCalls);
    }

    [Fact]
    public async Task Stay_LeavesTheBookingAlone()
    {
        var cut = RenderBookedWithLeaderOffer(new LeaderReplacedOffer("Олена Коваль", null));

        await cut.InvokeAsync(() => DockKeys.Single(k => k.Label == "Stay").OnClick.InvokeAsync());

        Assert.Empty(_fake!.LeaderCancelCalls);
        Assert.Empty(_fake.CancelCalls);
    }

    [Fact]
    public void ABookingWithNoLeaderChange_ShowsNeitherTheLineNorTheFreeCancel()
    {
        var cut = RenderBookedWithLeaderOffer(null);

        Assert.Empty(cut.FindAll("[data-testid='ev-leader-replaced']"));
        Assert.DoesNotContain("Cancel for free", DockKeys.Select(k => k.Label));
    }

    // #7479 / D26 — the facts of a booked class: «Де» with «Маршрут», «Що взяти», the window.
    [Fact]
    public void BookedClass_ShowsWhereWhatToBringAndTheCancelWindow()
    {
        var id = Guid.NewGuid();
        var start = Upcoming;
        var cut = RenderBooked(new EventDetailViewModel(id, "Вечірня віньяса", start, start.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4), StreetAddress: "Сагайдачного, 12", AddressLocality: "Київ", WhatToBring: "килимок, вода"));

        var facts = cut.Find("[data-testid='esv']");
        Assert.Contains("Сагайдачного, 12", facts.TextContent);
        Assert.Contains("килимок, вода", cut.Find("[data-testid='esv-bring']").TextContent);
        Assert.Contains("free until", cut.Find("[data-testid='esv-cancel']").TextContent);
        Assert.NotEmpty(cut.FindAll("a.esv-route"));
    }

    // D52-P8 (boards EventStudent, BookedSheet): the space's «Уточнення» follows the address on the booked «Де» line; the «Маршрут» link searches for the postal address only.
    [Fact]
    public void BookedClass_WhereLine_CarriesTheClarification_AndTheRouteDoesNot()
    {
        var id = Guid.NewGuid();
        var start = Upcoming;
        var cut = RenderBooked(new EventDetailViewModel(id, "Вечірня віньяса", start, start.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4), StreetAddress: "Сагайдачного, 12", AddressLocality: "Київ", AddressNote: "2 поверх"));

        var facts = cut.Find("[data-testid='esv']");
        Assert.Contains("Сагайдачного, 12, Київ · 2 поверх", facts.TextContent);
        var href = cut.Find("a.esv-route").GetAttribute("href")!;
        Assert.Contains(Uri.EscapeDataString("Сагайдачного, 12, Київ"), href);
        Assert.DoesNotContain(Uri.EscapeDataString("2 поверх"), href);
    }

    // #10379 (board BookedSheetPower, DEC-409) — the booked class says the planned outage as information, and the generator only when the premises declared one.
    [Fact]
    public void BookedClass_WithAnOutage_ShowsTheWindowTheGeneratorAndTheSource_AndNoKey()
    {
        var start = Upcoming;
        var cut = RenderBooked(new EventDetailViewModel(Guid.NewGuid(), "Вечірня віньяса", start, start.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4), PowerOutage: new EventPowerOutage("18:00–22:00", HasGenerator: true)));

        var row = cut.Find("[data-testid='ev-power']");
        Assert.Contains("18:00–22:00", row.TextContent);
        Assert.Contains("generator", row.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(row.QuerySelectorAll("button"));
        // #12325 (board BookedSheetPower): the one link is the source of the data.
        var source = Assert.Single(row.QuerySelectorAll("a"));
        Assert.Equal("https://github.com/uapowerguardkit/outage-data-ua", source.GetAttribute("href"));
        Assert.Equal("_blank", source.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", source.GetAttribute("rel"));
        Assert.Contains("outage-data-ua", source.TextContent);
    }

    [Fact]
    public void BookedClass_WithAnOutageAndNoGenerator_DoesNotMentionOne()
    {
        var start = Upcoming;
        var cut = RenderBooked(new EventDetailViewModel(Guid.NewGuid(), "Вечірня віньяса", start, start.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4), PowerOutage: new EventPowerOutage("18:00–22:00", HasGenerator: false)));

        Assert.DoesNotContain("generator", cut.Find("[data-testid='ev-power']").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BookedClass_WithNoOutage_HasNoPowerRow()
    {
        var start = Upcoming;
        var cut = RenderBooked(new EventDetailViewModel(Guid.NewGuid(), "Вечірня віньяса", start, start.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4)));

        Assert.Empty(cut.FindAll("[data-testid='ev-power']"));
    }

    [Fact]
    public void BookedClass_WithNothingToBring_HasNoBringRow()
    {
        var id = Guid.NewGuid();
        var start = Upcoming;
        var cut = RenderBooked(new EventDetailViewModel(id, "Вечірня віньяса", start, start.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4)));

        Assert.Empty(cut.FindAll("[data-testid='esv-bring']"));
    }

    // The window closed but the class has not begun: the line says so and gives the time the window closed (BookedSheetLate).
    [Fact]
    public void BookedClass_AfterTheWindow_SaysNoRefundAndWhenTheWindowClosed()
    {
        var id = Guid.NewGuid();
        var start = Upcoming;
        var cut = RenderBooked(new EventDetailViewModel(id, "Вечірня віньяса", start, start.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromDays(8)));

        var row = cut.Find("[data-testid='esv-cancel']");
        // #12490 (DeskEventStudentBooked) — one sentence in the section's own ink: «Без повернення оплати — вікно минуло о 15:00. Місце піде першому в черзі.»
        Assert.Matches(@"^With no refund — the window closed at \d\d:\d\d\. The seat goes to the first in the queue\.$", row.TextContent.Trim());
        Assert.DoesNotContain("esv-cancel--late", row.ClassName);
        Assert.Empty(row.QuerySelectorAll(".esv-cancel-sub"));
    }

    // #12490 (EventStudentBooked) — inside the window the line is «Без втрат — до 15:00 у день заняття.» when the window closes on the class's own day, and names the day otherwise.
    [Theory]
    [InlineData(4, true)]
    [InlineData(24, false)]
    public void BookedClass_InTheWindow_SaysUntilWhenAndWhetherItIsTheDayOfTheClass(int windowHours, bool onTheDay)
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2099, 3, 10, 17, 0, 0, TimeSpan.Zero);
        var cut = RenderBooked(new EventDetailViewModel(id, "Вечірня віньяса", start, start.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(windowHours)));

        var row = cut.Find("[data-testid='esv-cancel']");
        Assert.StartsWith("Cancel free until ", row.TextContent.Trim());
        Assert.Equal(onTheDay, row.TextContent.Contains("on the day of the class", StringComparison.Ordinal));
        Assert.Empty(row.QuerySelectorAll(".esv-cancel-sub"));
    }

    // #8301 / D26 — the booked student's head is the CLASS (EventStudentBooked): its title, «Записано · учитель · місце», the time range and the count to it.
    [Fact]
    public void BookedClass_HeadIsTheClass_WithTheTimeRangeAndTheCountdown()
    {
        var id = Guid.NewGuid();
        var cut = RenderBooked(new EventDetailViewModel(id, "Вечірня віньяса", Upcoming, Upcoming.AddMinutes(75), "Простір Дихання", Guid.NewGuid(), "Марія Бондар", Guid.NewGuid(), 12, 9, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4)));

        // D52-X68 (boards EventStudentBooked, DeskEventStudentBooked): the eyebrow «Записано · через …», the title, the date line, then the sections.
        Assert.Equal("Вечірня віньяса", cut.Find("[data-testid=esv-title]").TextContent.Trim());
        Assert.StartsWith("Booked · in ", cut.Find("[data-testid=esv-state]").TextContent.Trim());
        Assert.Matches(@"\d\d:\d\d", cut.Find("[data-testid=esv-when]").TextContent);
        Assert.Contains("Марія Бондар", cut.Find("[data-testid=esv-teacher]").TextContent);
        Assert.Contains("Простір Дихання", cut.Find("[data-testid=esv-space]").TextContent);
        Assert.Empty(cut.FindAll(".ev-status-pill--ok"));            // the board draws no «Ви записані» pill
        Assert.Empty(cut.FindAll(".ev-signup-row"));                 // nor the «Ви» block
        Assert.Empty(cut.FindAll(".ev-hero"));                       // the teacher is not the head any more
    }

    // D52-E16 (#11587, board EventStudentUnpaid) — a booking that still owes payment has the head of its own board: «Ви записані · через …», the title, one line
    // «пт, 16 жовтня · 19:00–20:00» and no time block, at both widths; the paid sheet keeps EventStudentBooked's head (the test above).
    [Fact]
    public void BookedStudentWhoOwes_HasTheUnpaidHead_NotThePaidOnesTimeBlock()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія Бондар", null, 12, 9, "BookingOpen", null, 30000,
                CancellationWindow: TimeSpan.FromHours(4)),
            myBooking: Guid.NewGuid(),
            paymentState: new BookingPaymentState(BookingPayFlow.Choice, 30000, CanPay: true, HasOutstandingDebt: true,
                Mark: BookingPaymentMark.AwaitingPayment, PayByUtc: Upcoming.AddDays(-1)));
        UseTransfer([]);

        var cut = RenderAsStudent(id);

        cut.WaitForElement("[data-testid=esv-state]");
        Assert.DoesNotContain("}", cut.Find("[data-testid=esv]").TextContent);   // a stray brace in the markup is drawn as text
        Assert.StartsWith("You're booked · in ", cut.Find("[data-testid=esv-state]").TextContent.Trim());
        Assert.DoesNotContain("esv-eyebrow--booked", cut.Find("[data-testid=esv-state]").ClassName);
        Assert.Equal("Вечірня віньяса", cut.Find("[data-testid=esv-title]").TextContent.Trim());
        Assert.Matches(@"^\S+, \d{1,2} \S+ · \d\d:\d\d–\d\d:\d\d$", cut.Find("[data-testid=esv-when]").TextContent.Trim());
        Assert.NotEmpty(cut.FindAll("[data-testid=ev-unpaid-banner]"));   // the pay block follows the head
    }

    // D52-E16 — one body, paid and unpaid alike: Де · Що взяти · Веде · Хто ще · Скасувати, the cancel terms last.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheBookedBody_ReadsWhereBringLeadsOthersThenCancel_PaidOrNot(bool owes)
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія Бондар", Guid.NewGuid(), 12, 9, "BookingOpen", null, 30000,
                CancellationWindow: TimeSpan.FromHours(4), StreetAddress: "Сагайдачного, 12", AddressLocality: "Київ", WhatToBring: "килимок, вода"),
            myBooking: Guid.NewGuid(),
            paymentState: owes
                ? new BookingPaymentState(BookingPayFlow.Choice, 30000, CanPay: true, HasOutstandingDebt: true, Mark: BookingPaymentMark.AwaitingPayment, PayByUtc: Upcoming.AddDays(-1))
                : new BookingPaymentState(BookingPayFlow.Choice, 30000, CanPay: false, HasOutstandingDebt: false, Mark: BookingPaymentMark.Paid));
        UseTransfer([]);

        var cut = RenderAsStudent(id);

        // paid: the sheet of EventStudentBooked (sections of the student sheet); owing: the unpaid head still draws the label rows until its layer
        var facts = "[data-testid='esv'] > .esv-head";
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(facts)));
        var labels = cut.FindAll(facts).Select(l => l.TextContent.Trim()).ToList();
        Assert.Equal(["Where", "What to bring", "Led by", "Who else", "Cancel"], labels);
    }

    // D52-E16 — the keys per state: paid «Зберегти як · Перенести · Скасувати запис»; not paid «Скасувати запис · Перенести · Оплатити», no «Зберегти як» before payment.
    [Theory]
    [InlineData(false, new[] { "Save as", "Reschedule", "Cancel booking" })]
    [InlineData(true, new[] { "Cancel booking", "Reschedule", "Pay" })]
    public void TheBookedDock_FollowsThePaymentState(bool owes, string[] expected)
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія Бондар", null, 12, 9, "BookingOpen", null, 30000,
                CancellationWindow: TimeSpan.FromHours(4)),
            myBooking: Guid.NewGuid(),
            paymentState: owes
                ? new BookingPaymentState(BookingPayFlow.Choice, 30000, CanPay: true, HasOutstandingDebt: true, Mark: BookingPaymentMark.AwaitingPayment, PayByUtc: Upcoming.AddDays(-1))
                : new BookingPaymentState(BookingPayFlow.Choice, 30000, CanPay: false, HasOutstandingDebt: false, Mark: BookingPaymentMark.Paid));
        UseTransfer([]);

        var cut = RenderAsStudent(id);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Equal(expected, dock.AllKeys().Select(k => k.Label).ToArray()));
    }

    // D52-E9 (#8301): a class that is today has no date line, and the desktop's one line keeps «сьогодні» before the time; the «Зберегти як» key wears the board's wallet glyph.
    [Fact]
    public void BookedClass_Today_HasNoDateLine_AndTheDeskLineSaysToday_AndSaveAsIsAWallet()
    {
        var id = Guid.NewGuid();
        // Upcoming is "now + 7 days" taken once, so this is a class half an hour ahead without a new wall-clock read; a minute ahead had already started when a
        // long test run reached this test. Within the last half hour of the studio's day that class is already
        // tomorrow's and the rule under test (the date line is for a day that is not today) says so by itself; the test then has nothing to assert about «today» and stops.
        var now = Upcoming.AddDays(-7);
        var start = now.AddMinutes(30);
        var studioTime = StudioClock;
        if (studioTime.ToDisplay(start).Date != studioTime.ToDisplay(now).Date)
            return;

        var cut = RenderBooked(new EventDetailViewModel(id, "Вечірня віньяса", start, start.AddMinutes(75), "Простір Дихання", Guid.NewGuid(), "Марія Бондар", Guid.NewGuid(), 12, 9, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4)));

        Assert.Contains("today", cut.Find("[data-testid=esv-when]").TextContent, StringComparison.OrdinalIgnoreCase);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Save as"));
        Assert.Equal("wallet", dock.AllKeys().Single(k => k.Label == "Save as").IconName);
    }

    [Fact]
    public void BookedClass_ShowsWhoLeadsWithAWriteLink_AndWhoElseIsBooked()
    {
        var id = Guid.NewGuid();
        var teacher = Guid.NewGuid();
        var space = Guid.NewGuid();
        var cut = RenderBooked(new EventDetailViewModel(id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), "Простір Дихання", space, "Марія Бондар", teacher, 12, 9, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4)));

        var leads = cut.Find("[data-testid='esv-teacher']");
        Assert.Contains("Марія Бондар", leads.TextContent);
        // #10305 — written to the space: a booking opens no TeacherStudentEdge, so a link to the teacher led to «not found».
        Assert.Equal($"/me/messages/c/new?space={space}", leads.QuerySelector("a.esv-route")!.GetAttribute("href"));

        var others = cut.Find("[data-testid='esv-others']").TextContent;
        Assert.Contains("9 of 12 booked", others);
        Assert.Contains("3 seats left", others);
        Assert.Contains("Other students' names are not shown.", others);   // #12490 — the booked note of EventStudentBooked, not the not-booked one
        Assert.DoesNotContain("We do not show who is booked", others);
    }

    // #10305 (owner, 2026-11-13) — an event with no space has no space to write to: «Написати» goes to its organizer.
    [Fact]
    public void BookedClassWithNoSpace_WriteLinkLeadsToTheOrganizer()
    {
        var id = Guid.NewGuid();
        var organizer = Guid.NewGuid();
        var cut = RenderBooked(new EventDetailViewModel(id, "Гітара вдома", Upcoming, Upcoming.AddHours(1), string.Empty, null, "Олена", null, 1, 1, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4), OwnerActorId: organizer));

        Assert.Equal($"/me/messages/c/new?with={organizer}", cut.Find("[data-testid='esv-teacher'] a.esv-route").GetAttribute("href"));
    }

    // #7479 — a person who holds a booking on a class with no studio can cancel it from the sheet: the dock offers the key (it offered none, a dead end).
    [Fact]
    public void BookedClass_WithNoStudio_OffersTheCancelKeyOnTheDock()
    {
        var id = Guid.NewGuid();
        var start = Upcoming;
        var cut = RenderBooked(new EventDetailViewModel(id, "Гітара вдома", start, start.AddHours(1), string.Empty, null, "Олена", null, 1, 1, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4), Location: "Хрещатик, 1"));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Cancel booking");
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == "Back");
    }

    // A slot with no studio has no tenant at all, and the same sheet stands (#7479): the place is its own typed address.
    [Fact]
    public void BookedClass_WithNoStudio_StillShowsItsAddressAndTheWindow()
    {
        var id = Guid.NewGuid();
        var start = Upcoming;
        var cut = RenderBooked(new EventDetailViewModel(id, "Гітара вдома", start, start.AddHours(1), string.Empty, null, "Олена", null, 1, 1, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4), Location: "Хрещатик, 1", WhatToBring: "гітару"));

        Assert.Contains("Хрещатик, 1", cut.Find("[data-testid='esv']").TextContent);
        Assert.Contains("free until", cut.Find("[data-testid='esv-cancel']").TextContent);
    }

    // #9239 (BookedSheetSaveAs) — «У календар» / «У Wallet» are no longer pills of the body: the dock carries ONE key «Зберегти як», before the destructive one, and it opens two options.
    [Fact]
    public async Task BookedClass_SaveAsKeyOpensTwoOptions_CalendarListsRows_AndWalletRefusesPlainly()
    {
        var id = Guid.NewGuid();
        var start = Upcoming;
        var cut = RenderBooked(new EventDetailViewModel(id, "Вечірня віньяса", start, start.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4)));

        Assert.Empty(cut.FindAll(".ev-bactions"));
        Assert.Empty(cut.FindAll("button.ev-bbtn"));
        Assert.Empty(cut.FindAll(".ev-bcal"));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Save as"));
        var keys = dock.AllKeys().ToList();
        Assert.Equal(DockKeyKind.Danger, keys[^1].Kind);
        Assert.Equal(["Save as", "Reschedule"], keys.Skip(keys.Count - 3).Take(2).Select(k => k.Label));   // D52-E11 — the move stands between «Зберегти як» and the cancel
        Assert.Empty(cut.FindAll("[data-testid='ev-saveas']"));

        await cut.InvokeAsync(() => keys.Single(k => k.Label == "Save as").OnClick.InvokeAsync());
        Assert.Equal(2, cut.FindAll("button.ev-saveas-opt").Count);

        cut.Find("[data-testid='ev-saveas-calendar']").Click();
        Assert.Equal(3, cut.FindAll("a.ev-bcal-row").Count);
        Assert.Contains("calendar.google.com", cut.FindAll("a.ev-bcal-row")[0].GetAttribute("href"));
        // D52-X53 (#11913): Google's description and the file's carry the absolute link to the class.
        Assert.Contains(Uri.EscapeDataString($"/me/event/{id}"), cut.FindAll("a.ev-bcal-row")[0].GetAttribute("href"));
        var icsHref = cut.FindAll("a.ev-bcal-row")[1].GetAttribute("href")!;
        Assert.Contains($"/me/event/{id}", Uri.UnescapeDataString(icsHref));
        Assert.StartsWith("data:text/calendar;charset=utf-8,", icsHref);

        // What a calendar app receives: one event with the class's title, its times in UTC and its address.
        var ics = Uri.UnescapeDataString(icsHref["data:text/calendar;charset=utf-8,".Length..]);
        var lines = ics.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["BEGIN:VCALENDAR", "VERSION:2.0"], lines[..2]);
        Assert.Contains("SUMMARY:Вечірня віньяса", lines);
        Assert.Contains($"DTSTART:{Upcoming.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}", lines);
        Assert.Contains($"DTEND:{Upcoming.AddHours(1).UtcDateTime:yyyyMMdd'T'HHmmss'Z'}", lines);
        Assert.Contains("END:VEVENT", lines);
        Assert.Equal("END:VCALENDAR", lines[^1]);

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Save as").OnClick.InvokeAsync());
        cut.Find("[data-testid='ev-saveas-wallet']").Click();
        Assert.Contains("not available yet", cut.Find(".ev-saveas p.ev-terms[role='status']").TextContent);
    }

    // DEC-253 (#7429): an online class's .ics and Google link say «Online · FlowOS» and point at the class in FlowOS; the room link is not in either, because the model cannot carry it (INV-SCH-012).
    [Fact]
    public async Task BookedOnlineClass_CalendarOutputsCarryTheFlowOsLink_AndNeverTheRoomLink()
    {
        var id = Guid.NewGuid();
        var start = Upcoming;
        var cut = RenderBooked(new EventDetailViewModel(id, "Вечірня віньяса", start, start.AddHours(1), "Простір Дихання", Guid.NewGuid(), "Марія", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(4), Format: "Online", MeetingProvider: "Zoom"));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Save as"));
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Save as").OnClick.InvokeAsync());
        cut.Find("[data-testid='ev-saveas-calendar']").Click();

        var rows = cut.FindAll("a.ev-bcal-row");
        var google = Uri.UnescapeDataString(rows[0].GetAttribute("href")!);
        var ics = Uri.UnescapeDataString(rows[1].GetAttribute("href")!["data:text/calendar;charset=utf-8,".Length..]);
        var classLink = $"/me/event/{id}";

        Assert.Contains(classLink, google);
        Assert.Contains("FlowOS", google);
        Assert.Contains(classLink, ics);
        Assert.Contains("DESCRIPTION:Online · FlowOS", ics);
        Assert.DoesNotContain("zoom", google + ics, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("meet.google", google + ics, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(typeof(EventDetailViewModel))]
    [InlineData(typeof(FlowOS.Web.Scheduling.PublicSlotDetail))]
    public void TheModelsBehindAddToCalendar_CannotCarryTheRoomLink(Type model)
    {
        var names = model.GetProperties().Select(p => p.Name);
        Assert.DoesNotContain(names, n => n.Contains("MeetingLink", StringComparison.OrdinalIgnoreCase)
            || n.Contains("MeetingUrl", StringComparison.OrdinalIgnoreCase)
            || n.Contains("JoinUrl", StringComparison.OrdinalIgnoreCase)
            || n.Contains("JoinLink", StringComparison.OrdinalIgnoreCase));
    }

    // #9045 — the boards (DeskBooked, BookedSheet, EventStudent, BookingLink) draw a student's cancel with no
    // reason field, no blocked key and no trust warning: the confirm key is live at once and the booking is
    // cancelled under a fixed code, the way a reschedule carries «reschedule».
    [Fact]
    public async Task StudentCancel_AsksForNoReason_AndCancelsUnderAFixedCode()
    {
        var id = Guid.NewGuid();
        var booking = Guid.NewGuid();
        var start = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", start, start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(24)),
            myBooking: booking);
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(user)))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Cancel booking"));
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Cancel booking").OnClick.InvokeAsync());

        // the positive half: the step really is open (a FlowConfirmStep is drawn), so the absences below mean something
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-confirm-step]")));
        Assert.Empty(cut.FindAll(".ev-reason"));
        Assert.Empty(cut.FindAll(".ev-cancel-warn"));
        Assert.True(dock.AllKeys().Single(k => k.Label == "Cancel booking").Enabled);

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Cancel booking").OnClick.InvokeAsync());

        var call = Assert.Single(_fake!.CancelCalls);
        Assert.Equal(booking, call.BookingId);
        Assert.Equal("student_cancelled", call.ReasonCode);
    }

    // #4344 — a class that has BEGUN gets no window notice: «The class has finished» / «in progress» already
    // answers the same question, and two banners saying one thing is noise. Guards the deliberate silence,
    // which is otherwise indistinguishable from having forgotten the case.
    [Fact]
    public void StartedClass_ExplainsItselfOnce_NotTwice()
    {
        var id = Guid.NewGuid();
        var start = DateTimeOffset.UtcNow.AddHours(-48);
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", start, start.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, null,
            CancellationWindow: TimeSpan.FromHours(24)),
            myBooking: Guid.NewGuid());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<EventDetail>(ps => ps
            .AddCascadingValue(Task.FromResult(new AuthenticationState(user)))
            .Add(p => p.SlotId, id).Add(p => p.AsPage, true));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=esv-state]")));   // the closed sheet says «ended» once, in the eyebrow (D52-X68, EventStudentBookedPast)
        Assert.DoesNotContain("Cancellation closes", cut.Markup);
    }

    // #3402 — a booking that still needs an online payment gets a real «Оплатити» dock key, and clicking
    // it generates an actual LiqPay checkout (not the transient, page-local state the defect was named
    // for). Guards both halves: the key appears, and clicking it produces the real form the student pays
    // through — a screenshot of the key existing would not prove it works (component-canon note).
    [Fact]
    public async Task UnpaidBooking_OffersPayKey_AndGeneratesARealCheckout()
    {
        var id = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: bookingId)
        {
            PaymentState = new FlowOS.Web.Scheduling.BookingPaymentState(FlowOS.Web.Payments.BookingPayFlow.OnlineRequired, 25000, CanPay: true, HasOutstandingDebt: true),
            Checkout = FlowOS.Modules.Payments.Application.Commands.OnlineCheckoutResult.FromLiqPay(
                new FlowOS.Modules.Payments.Application.Commands.LiqPayCheckoutResult("encoded-data", "sig", bookingId)),
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.AllKeys(), k => k.Label == PayKeyLabel);

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == PayKeyLabel).OnClick.InvokeAsync());

        // #7352 — the key opens the sheet of ways first; nothing is charged until the sum key confirms «Карткою».
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pw-way").Count));
        Assert.Equal("true", cut.FindAll(".pw-way")[0].GetAttribute("aria-checked"));
        Assert.Equal("true", cut.FindAll(".pw-way")[2].GetAttribute("aria-disabled"));
        Assert.False(client.PaymentInitiated);
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label.StartsWith(PayKeyLabel + " ", StringComparison.Ordinal)).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(client.PaymentInitiated));
        Assert.Null(client.ChosenProvider);
        Assert.Contains("encoded-data", cut.Markup);
        Assert.Contains("https://www.liqpay.ua/api/3/checkout", cut.Markup);
    }

    // #14114 — the app's «Оплатити» opens /me/feed?event=…&pay={booking}: the ways are open at once, nothing is charged by the address, and the provider sends the payer back to the class alone.
    // A debt already settled, or the booking of somebody else, leaves the class as it is.
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task ThePayLinkOfMyOwnBooking_OpensTheWaysToPay(bool mine, bool owes, bool opens)
    {
        var (id, bookingId) = (Guid.NewGuid(), Guid.NewGuid());
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: bookingId)
        {
            PaymentState = new FlowOS.Web.Scheduling.BookingPaymentState(FlowOS.Web.Payments.BookingPayFlow.OnlineRequired, 25000, CanPay: true, HasOutstandingDebt: owes),
            Checkout = FlowOS.Modules.Payments.Application.Commands.OnlineCheckoutResult.FromLiqPay(
                new FlowOS.Modules.Payments.Application.Commands.LiqPayCheckoutResult("encoded-data", "sig", bookingId)),
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo($"/me/feed?event={id}&pay={bookingId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)
                .Add(p => p.Intent, EventDetailIntent.AcceptPayment).Add(p => p.IntentBookingId, mine ? bookingId : Guid.NewGuid())));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        cut.WaitForAssertion(() => Assert.Equal(opens, cut.FindAll(".pw-way").Count > 0));
        Assert.False(client.PaymentInitiated);
        if (!opens)
            return;

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label.StartsWith(PayKeyLabel + " ", StringComparison.Ordinal)).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(client.PaymentInitiated));
        Assert.EndsWith($"/me/feed?event={id}", client.ReturnUrl, StringComparison.Ordinal);
    }

    // #11046 (board PayTwoOnline) — a space with BOTH online acquirers connected: one row each (monobank first, preselected), the payer picks one, and that one reaches the checkout.
    [Theory]
    [InlineData(0, FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.Monobank)]
    [InlineData(1, FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.LiqPay)]
    public async Task TwoConnectedAcquirers_OneRowEach_AndTheChosenOneReachesTheCheckout(int rowToPick, FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider expected)
    {
        var id = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: bookingId)
        {
            PaymentState = new FlowOS.Web.Scheduling.BookingPaymentState(
                FlowOS.Web.Payments.BookingPayFlow.OnlineRequired, 25000, CanPay: true, HasOutstandingDebt: true,
                OnlineProviders: [FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.Monobank, FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.LiqPay]),
            Checkout = FlowOS.Modules.Payments.Application.Commands.OnlineCheckoutResult.FromLiqPay(
                new FlowOS.Modules.Payments.Application.Commands.LiqPayCheckoutResult("encoded-data", "sig", bookingId)),
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == PayKeyLabel).OnClick.InvokeAsync());

        // monobank, LiqPay, «На місці», the muted «Абонемент» — and no single «By card» row beside the two.
        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".pw-way").Count));
        var rows = cut.FindAll(".pw-way");
        Assert.Contains("monobank", rows[0].TextContent);
        Assert.Contains("Apple Pay · Google Pay", rows[0].TextContent);
        Assert.Contains("LiqPay", rows[1].TextContent);
        Assert.DoesNotContain(rows, r => r.TextContent.Contains("By card", StringComparison.Ordinal));
        Assert.Equal("true", rows[0].GetAttribute("aria-checked"));

        cut.FindAll(".pw-way")[rowToPick].Click();
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label.StartsWith(PayKeyLabel + " ", StringComparison.Ordinal)).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(client.PaymentInitiated));
        Assert.Equal(expected, client.ChosenProvider);
    }

    // #3637/#3656 — the negative half of the test above, and the one that actually guards the money. The
    // domain still PERMITS a second charge against a booking drawn from a membership (#3656 tracks that);
    // until it refuses there, this dock condition is the only thing standing between a student and paying
    // for a class their membership already covered. `CanPay` alone is true here — it reads a missing order
    // as "may be owed" — so a revert of OwesPayment to NeedsPayment offers «Оплатити», and taking that key
    // PROVISIONS the order and makes the debt real. Without this case the guard passes for the wrong
    // reason: every other pay test seeds HasOutstandingDebt: true, so deleting the guard fails nothing.
    [Fact]
    public void MembershipDrawnBooking_WithdrawsThePayKey_EvenThoughCanPayIsTrue()
    {
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid())
        {
            PaymentState = new FlowOS.Web.Scheduling.BookingPaymentState(FlowOS.Web.Payments.BookingPayFlow.OnlineRequired, 25000, CanPay: true, HasOutstandingDebt: false),
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        // Asserted against a dock that DID render keys, so an empty result cannot pass for the wrong reason.
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == PayKeyLabel);
        Assert.NotEmpty(dock.AllKeys());   // #8251 — a booked student's dock has no «Назад» (EventStudent)
        Assert.False(client.PaymentInitiated);
    }

    private static IReadOnlyList<string> BookedTags(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll("[data-testid='esv-tags'] .esv-tag").Select(e => e.TextContent.Trim()).ToList();

    // #12799 (D52-X86, board EventStudentBookedOffer) — the offer and the payment mark are one row under the date; the old badge row under the sheet is gone.
    [Theory]
    [InlineData(FlowOS.Web.Components.Shared.BookingPaymentMark.Paid, false, new[] { "Offer", "Paid" })]
    [InlineData(FlowOS.Web.Components.Shared.BookingPaymentMark.Refunded, false, new[] { "Offer", "Refunded" })]
    [InlineData(FlowOS.Web.Components.Shared.BookingPaymentMark.AwaitingPayment, true, new[] { "Offer" })]
    public void BookedSheet_DrawsOfferAndPaymentMarkUnderTheDate_NotInABadgeRow(
        FlowOS.Web.Components.Shared.BookingPaymentMark mark, bool owes, string[] expected)
    {
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid(), myBookingIsTrial: true, trialIsDiscounted: true)
        {
            PaymentState = new FlowOS.Web.Scheduling.BookingPaymentState(
                FlowOS.Web.Payments.BookingPayFlow.StudioOnly, 25000, CanPay: owes, HasOutstandingDebt: owes, Mark: mark),
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        string Text(string e) => e == "Offer" ? "Discounted first class" : e;
        cut.WaitForAssertion(() => Assert.Equal(expected.Select(Text), BookedTags(cut)));
        Assert.Empty(cut.FindAll(".ev-badges, .ev-trial-badge, .ev-payment-label"));
    }

    // #5745 — the status line (revision 2; it was the price row) states how the viewer's OWN booking is covered, in the same terms the feed
    // card already uses (#5622): found on staging showing the bare amount with no status at all for a
    // membership-covered booking, while the card for that same booking said «Абонемент».
    [Fact]
    public void MembershipDrawnBooking_StatusLineShowsTheMembershipMark()
    {
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid())
        {
            PaymentState = new FlowOS.Web.Scheduling.BookingPaymentState(
                FlowOS.Web.Payments.BookingPayFlow.StudioOnly, 25000, CanPay: true, HasOutstandingDebt: false,
                Mark: FlowOS.Web.Components.Shared.BookingPaymentMark.Membership),
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.Equal(["Membership"], BookedTags(cut)));
        // #5803 — PublicPriceDisplay's shape ("250 ₴"), not the internal "250.00 UAH" this row
        // regressed to: found live next to this exact «Абонемент» mark.
        Assert.DoesNotContain("250\u00A0₴", cut.Markup);   // #8301 — the booked sheet (BookedSheet) draws no price; only a debt shows one
        Assert.DoesNotContain("UAH", cut.Markup);
    }

    // #4345 — a class that already happened stops offering the prepay checkout, even though OwesPayment is
    // still true: it is money-state, not clock-state, and no domain guard refuses `InitiateBookingPaymentAsync`
    // for a past class (unlike #4344's cancel window, this was not a keys-vs-guards bug — nothing anywhere
    // refused it). Owner ruling: debt for a class already held settles through the studio-side path
    // (`RecordPaymentSheet`/`DebtDetail`), not this surface's future-booking prepay flow. Asserted against a
    // dock that DID render keys (Back), so an empty result cannot pass for the wrong reason — same shape as
    // the membership case above, which is this test's positive control (#3402's own test already proves the
    // key renders when OwesPayment is true and the class is upcoming).
    [Fact]
    public void PastClass_WithdrawsThePayKey_EvenThoughOwesPaymentIsTrue()
    {
        var id = Guid.NewGuid();
        var start = DateTimeOffset.UtcNow.AddHours(-48);
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", start, start.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid())
        {
            PaymentState = new FlowOS.Web.Scheduling.BookingPaymentState(FlowOS.Web.Payments.BookingPayFlow.OnlineRequired, 25000, CanPay: true, HasOutstandingDebt: true),
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        Assert.DoesNotContain(dock.AllKeys(), k => k.Label == PayKeyLabel);
        Assert.NotEmpty(dock.AllKeys());   // #8251 — a booked student's dock has no «Назад» (EventStudent)
        Assert.False(client.PaymentInitiated);
    }

    // #3408 — the studio's LiqPay credential predates the public-key split, so pressing the key refuses.
    // Uncaught, that took the whole circuit down: the student saw a crashed page, and the studio owner —
    // the only person who could fix it — was told nothing. The refusal must arrive as a notice naming the
    // remedy, with the booking untouched.
    [Fact]
    public async Task PayKey_WhenTheStudiosProviderRefuses_ShowsANotice_AndDoesNotCrash()
    {
        var id = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: bookingId)
        {
            PaymentState = new FlowOS.Web.Scheduling.BookingPaymentState(FlowOS.Web.Payments.BookingPayFlow.OnlineRequired, 25000, CanPay: true, HasOutstandingDebt: true),
            CheckoutRefusal = "payment.liqpay_public_key_missing",
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == PayKeyLabel).OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pw-way")));
        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label.StartsWith(PayKeyLabel + " ", StringComparison.Ordinal)).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("ev-notice", cut.Markup));
        // The remedy is named, and no LiqPay form was rendered for a checkout that never existed.
        Assert.Contains("payment settings", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("https://www.liqpay.ua/api/3/checkout", cut.Markup);
    }

    [Fact]
    public void NotFound_DockIsCloseOnly_NoBookingKey()
    {
        UseClient(null);

        var cut = Render<EventDetail>(ps => ps.Add(p => p.SlotId, Guid.NewGuid()).Add(p => p.AsPage, true));

        // #2557 — this message is localized now; under the invariant/EN test culture it renders in English.
        Assert.Contains("not found", cut.Markup);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Back");
        Assert.DoesNotContain(dock.AllKeys(), k => k.Label is "Book" or "Cancel" or "Join the waitlist");
    }





    // A paid booking of a class ahead: no status pill, no filled banner, no success notice, no pay choice.
    [Fact]
    public void BookedViewer_OfAPaidClassAhead_SeesNoPaymentPill_NoBannerNoticeOrPayChoice()
    {
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, 25000),
            myBooking: Guid.NewGuid())
        {
            PaymentState = new FlowOS.Web.Scheduling.BookingPaymentState(
                FlowOS.Web.Payments.BookingPayFlow.Choice, 25000, CanPay: false, HasOutstandingDebt: false,
                Mark: FlowOS.Web.Components.Shared.BookingPaymentMark.Paid),
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        // #12490 (EventStudentBooked, DeskEventStudentBooked) — the booked head draws no payment pill at all: neither «Ви записані» (#8301) nor «Оплачено».
        cut.WaitForElement("[data-testid='esv-state']");
        Assert.Empty(cut.FindAll(".ev-status"));
        Assert.Empty(cut.FindAll(".ev-payment-label"));
        // The filled banner / notice are gone.
        Assert.Empty(cut.FindAll(".ev-banner"));
        Assert.Empty(cut.FindAll(".ev-notice"));
        // A booked viewer is not offered the pay choice.
        Assert.Empty(cut.FindAll(".ev-pay"));
        Assert.Empty(cut.FindAll(".ev-pay-fact"));
    }

    [Fact]
    public void StudentWithNoBooking_SeesNoSignUpRowAtAll()
    {
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, 25000))
        {
            MyParticipant = new FlowOS.Web.Scheduling.MyParticipantView("Ірина Бондар", null),
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForElement(".esv");
        Assert.Empty(cut.FindAll(".ev-signup-row"));
    }

    // A successful booking adds nothing the status line does not say, so it raises no «You're booked» notice.
    [Fact]
    public async Task SuccessfulBooking_RaisesNoNotice()
    {
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Пробний клас", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, null),
            hasMembership: false);
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Book").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(client.Registered));
        Assert.Empty(cut.FindAll(".ev-notice"));
    }

    // #6668 — a seeded demo space: the resolver already dropped «зараз», the surface says why.
    [Fact]
    public void ADemoSpace_OffersNoPayNow_AndSaysWhy()
    {
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 35000))
        {
            PayFlow = BookingPayFlow.StudioOnly,
            DemoSpace = true,
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        // D52-X24 (board DetailPayOnSite, #12260): the price row says «pay on the spot»; the demo explanation is not drawn.
        Assert.Equal("pay on the spot", cut.Find("[data-testid=esv-pay-onsite]").TextContent);
        Assert.Empty(cut.FindAll(".ev-pay-note, .ev-pay-fact"));
        Assert.DoesNotContain("Demo space", cut.Markup);
        Assert.DoesNotContain("Pay now", cut.Markup);
        Assert.Empty(cut.FindAll(".ev-pay input"));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Book");
    }

    // The control for the test above: the same priced class in a space that is NOT a demo says nothing of the kind.
    [Fact]
    public void ANonDemoSpace_SaysNothingAboutDemo()
    {
        var id = Guid.NewGuid();
        var client = new FakeEventDetailClient(
            new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.Empty, "Олена", null, 8, 4, "BookingOpen", null, 35000))
        {
            PayFlow = BookingPayFlow.StudioOnly,
        };
        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=esv-pay-onsite]")));

        Assert.DoesNotContain("Demo space", cut.Markup);
    }


    // D52-N1 / #9332 — no active role: the owner of a space is the host of every class of their own tenant, so one who also BOOKED a class of it
    // sees the host screen with the roster. The student's view of it (board EventOwnerBookedStudent, DEC-377 / #8350) is carried by the role filter «Відвідую» once it exists.
    [Fact]
    public void OwnerBooked_TheSpacesOwner_SeesTheHostScreen_WithoutAnyFacet()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null),
            myBooking: Guid.NewGuid());
        UseSignUps(Person("Ірина Шевчук"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Edit"));
        cut.WaitForAssertion(() => Assert.Contains("Ірина Шевчук", cut.Markup));
    }

    [Fact]
    public void OwnerNotBooked_AsSpace_ShowsTheRoster_AndTheHostKeys_Control()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Ранкова Hatha", Upcoming, Upcoming.AddHours(1), "My Studio", tenantId, "Олена", null, 8, 4, "BookingOpen", null, null));
        UseSignUps(Person("Ірина Шевчук"));
        ActivateHostFacet();

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains("Ірина Шевчук", cut.Markup));
        Assert.Contains(dock.AllKeys(), k => k.Label == "Edit");
    }

    // ── #8254 — the not-booked student's sheet (board Detail) ──────────────────────────────────────

    // Behind the flag the route `/me/event/{id}` is a link to the feed with the sheet open, so the sheet itself is the component the feed draws: EventDetail, not the page.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderSheetAsStudent(Guid slotId) =>
        Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, slotId).Add(p => p.AsPage, true)));

    [Fact]
    public void ANotBookedStudent_SeesTheBoardSheet_AndNotTheOldPlaceBlock()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Інь-йога", Upcoming, Upcoming.AddMinutes(75), "Йога-лофт", Guid.NewGuid(), "Олена Коваль", Guid.NewGuid(), 12, 9, "BookingOpen", "Зал 2", 30000));

        var cut = RenderSheetAsStudent(id);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".esv")));
        Assert.Equal("Інь-йога", cut.Find("[data-testid=esv-title]").TextContent);
        Assert.Equal(4, cut.FindAll(".esv-head").Count);   // Where · Led by · Price · Places
        Assert.Contains("Олена Коваль", cut.Find("[data-testid=esv-teacher]").TextContent);
        Assert.Empty(cut.FindAll(".ev-where, .ev-hero, .ev-sdiv"));
    }

    // ── #10655 (board EventQueue, owner 17.11) — the sheet of a student who WAITS for the class.

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderQueued(
        long? price = 30000, bool telegram = false, string push = "default", FlowOS.Web.Booking.MembershipVisitsLeft? membership = null,
        bool trialEligible = false, bool trialDiscounted = false, long? trialPrice = null)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(
            new EventDetailViewModel(id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), "Простір Дихання", tenantId, "Марія", Guid.NewGuid(), 1, 1, "BookingOpen", "Світлий зал", price),
            myQueueEntry: new FlowOS.Web.Booking.StudentQueuedEntryDto(Guid.NewGuid(), tenantId, "Простір Дихання", id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), 2),
            trialEligible: trialEligible, trialIsDiscounted: trialDiscounted, trialDiscountedPriceKopecks: trialPrice);
        var connect = Substitute.For<FlowOS.Web.Telegram.ITelegramConnectClient>();
        connect.GetAsync(tenantId, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new FlowOS.Web.Telegram.TelegramConnectionDto(telegram, null));
        Services.AddScoped(_ => connect);
        JSInterop.Setup<string>("flowosPushPermission").SetResult(push);
        _ = Services.GetRequiredService<IEventDetailClient>();   // the fake is made on first resolve; it is the one the page will read
        _fake!.MembershipLeftAfter = membership;
        return RenderSheetAsStudent(id);
    }

    [Fact]
    public void AStudentInTheQueue_SeesTheBoardSheet_WithPlaceHoldRuleAndThePrice_NotTheOldBody()
    {
        var cut = RenderQueued();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eqv")));
        var text = cut.Find(".eqv").TextContent.Replace("\u00A0", " ");
        Assert.Contains("You are number 2 in the queue.", text);
        Assert.Contains("up to 2 h (30 min when the class is within 2 h)", text);
        Assert.Contains("While you wait nothing is charged. When you take the place — 300", cut.Find("[data-testid=eqv-pay]").TextContent.Replace("\u00A0", " "));
        Assert.Empty(cut.FindAll(".ev-where, .ev-hero, .esv"));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Contains(dock.AllKeys(), k => k.Label == "Leave the queue");
    }

    // #12055 — the queue line names what the seat will cost THIS person: their discounted first class, or nothing for a free one.
    [Fact]
    public void TheQueueSheet_OfANewcomerWithADiscountedFirstClass_NamesTheFirstClassPrice()
    {
        var cut = RenderQueued(price: 50_000, trialEligible: true, trialDiscounted: true, trialPrice: 30_000);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eqv")));
        var pay = cut.Find("[data-testid=eqv-pay]").TextContent.Replace("\u00A0", " ");
        Assert.Contains("When you take the place — 300", pay);
        Assert.DoesNotContain("500", pay);
    }

    [Fact]
    public void TheQueueSheet_OfANewcomerWithAFreeFirstClass_SaysNothingIsCharged()
    {
        var cut = RenderQueued(price: 50_000, trialEligible: true);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eqv")));
        Assert.Equal("While you wait nothing is charged.", cut.Find("[data-testid=eqv-pay]").TextContent);
    }

    [Fact]
    public void TheQueueSheet_SaysWhichChannelsReachThePerson_PushByThePermissionAndTelegramByTheBinding()
    {
        var granted = RenderQueued(telegram: true, push: "granted");
        granted.WaitForAssertion(() => Assert.Single(granted.FindAll(".eqv")));
        Assert.Equal("allowed", granted.Find("[data-testid=eqv-push] .eqv-row-val").TextContent);
        Assert.Equal("connected", granted.Find("[data-testid=eqv-telegram] .eqv-row-val").TextContent);
    }

    [Fact]
    public void TheQueueSheet_WithoutPermissionOrBinding_SaysOffAndNotConnected()
    {
        var cut = RenderQueued(telegram: false, push: "denied");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eqv")));
        Assert.Equal("off", cut.Find("[data-testid=eqv-push] .eqv-row-val").TextContent);
        Assert.Equal("not connected", cut.Find("[data-testid=eqv-telegram] .eqv-row-val").TextContent);
    }

    [Fact]
    public void TheQueuePaymentLine_NamesWhatTheMembershipWillHoldAfterTheClass_OrJustTheMembershipWhenUnlimited_OrNothingForAFreeClass()
    {
        var counted = RenderQueued(membership: new FlowOS.Web.Booking.MembershipVisitsLeft(false, 4));
        counted.WaitForAssertion(() => Assert.Single(counted.FindAll(".eqv")));
        Assert.Equal("While you wait nothing is charged. When you take the place — your membership, 4 left.", counted.Find("[data-testid=eqv-pay]").TextContent);
    }

    [Fact]
    public void AFreeClassQueue_PromisesOnlyThatNothingIsCharged()
    {
        var cut = RenderQueued(price: null);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eqv")));
        Assert.Equal("While you wait nothing is charged.", cut.Find("[data-testid=eqv-pay]").TextContent);
    }

    [Fact]
    public void ADraftClass_IsNotFoundForAStudent()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Інь-йога", Upcoming, Upcoming.AddMinutes(75), "Йога-лофт", Guid.NewGuid(), "Олена Коваль", Guid.NewGuid(), 12, 0, "Draft", "Зал 2", 30000));

        var cut = RenderSheetAsStudent(id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-msg")));   // D52-X76 answer 7 — a draft is the host's alone
        Assert.Empty(cut.FindAll(".esv"));
    }

    // #8254 layer 2 — the deep link is the feed with the sheet open (the board draws the class as a sheet over the feed); the route has no page of its own since the flag went (#10947).
    [Fact]
    public void TheClassRoute_LandsOnTheFeedWithTheSheetNamed()
    {
        var id = Guid.NewGuid();
        UseClient(new EventDetailViewModel(id, "Інь-йога", Upcoming, Upcoming.AddMinutes(75), "Йога-лофт", Guid.NewGuid(), "Олена Коваль", Guid.NewGuid(), 12, 9, "BookingOpen", "Зал 2", 30000));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetailPage>(cps => cps.Add(p => p.SlotId, id)));

        Assert.EndsWith($"/me/feed?event={id}", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Empty(cut.FindAll(".ev-shell"));
    }

    // ── DEC-377 / #8350 — the host who LEADS her own class (board EventOwnerLeads) ──────────────────

    private static EventAccessResult AccessFor(PersonOccurrenceRoles roles, FlowOS.Modules.Scheduling.Domain.ValueObjects.OccurrenceRelationFlags personal, bool inOwnSpace)
        => new(roles, EventAccess.For(new PersonOccurrence(Guid.NewGuid(), DateTimeOffset.UtcNow, personal, inOwnSpace, false), new EventFacts()));

    private static readonly EventAccessResult LeadsOwnClass = AccessFor(
        PersonOccurrenceRoles.Teaching | PersonOccurrenceRoles.OwnSpace, FlowOS.Modules.Scheduling.Domain.ValueObjects.OccurrenceRelationFlags.Leads, inOwnSpace: true);

    private static FlowOS.Web.Booking.ClassRosterView OwnerLeadsRoster(FlowOS.Web.Booking.ClassRosterRole role = FlowOS.Web.Booking.ClassRosterRole.LeaderAndSpace) => new(
        role, 12, 2, 1, 1, 0, 0, 30000,
        [
            new FlowOS.Web.Booking.ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Ірина Шевчук", true, "Confirmed", "після травми коліна", FlowOS.Web.Components.Shared.BookingPaymentMark.Paid, null, 30000),
            new FlowOS.Web.Booking.ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Тетяна Гнатюк", false, "Confirmed", null, FlowOS.Web.Components.Shared.BookingPaymentMark.AwaitingPayment, null, DueKopecks: 30000),
        ],
        [new FlowOS.Web.Booking.ClassRosterQueueRow(1, Guid.NewGuid(), "Ольга Мельник")]);

    private (FakeEventAccessClient Access, FakeClassRosterClient Roster) UseOwnerLeadsDetail(EventAccessResult access, FlowOS.Web.Booking.ClassRosterView? roster)
    {
        var accessClient = UseFollowerDetail(access);
        var rosterClient = new FakeClassRosterClient(roster);
        Services.AddScoped<FlowOS.Web.Booking.IClassRosterClient>(_ => rosterClient);
        return (accessClient, rosterClient);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderAsHost(Guid slotId, Guid tenantId) =>
        Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(HostUser(Guid.NewGuid(), tenantId))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, slotId).Add(p => p.AsPage, true)));

    private EventDetailViewModel OwnerLeadsModel(Guid id, Guid tenantId)
        => new(id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), "Простір Дихання", tenantId, "Олена Коваль", null, 12, 2, "BookingOpen", "Світлий зал", 30000);

    [Fact]
    public void TheHostWhoLeads_SeesTheOwnerLeadsView_WithNotesAndTheSum_AndNotTheOldBody()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());

        var cut = RenderAsHost(id, tenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        var text = cut.Find(".eov").TextContent.Replace("\u00A0", " ");
        Assert.Contains("Ірина Шевчук", text);
        Assert.Contains("note: після травми коліна", text);
        Assert.Contains("300 ₴", text);
        Assert.Contains("Світлий зал", text);
        Assert.Empty(cut.FindAll(".ev-hero, .ev-signup-row, .ev-signup-head"));
    }

    // #7680 layer 3 (board RentCancel) — the hall owner looking at a practitioner's rented class: «Правила залу» and «Скасувати оренду», nothing of the renter's.
    private static FlowOS.Web.Booking.ClassRosterView HallOwnerRoster(Guid? requestId, bool rentPaid = true) => new(
        FlowOS.Web.Booking.ClassRosterRole.Space, 12, 4, 0, 0, 0, 0, 0L, [], [], HallCountOnly: true,
        Rental: new FlowOS.Web.Booking.RentedClassFacts("Марія Бондар", Guid.NewGuid(), 40000, RentPaid: rentPaid, ShelterMinutes: null, HasShelter: false, DurationMinutes: 60, RequestId: requestId));

    private static readonly EventAccessResult OwnsSpaceOnly = AccessFor(
        PersonOccurrenceRoles.OwnSpace, FlowOS.Modules.Scheduling.Domain.ValueObjects.OccurrenceRelationFlags.None, inOwnSpace: true);

    [Fact]
    public void TheHallOwnersDock_OfARentedClass_HasTheRulesAndTheRentalCancel_AndNoBroadcastOrEdit()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        UseOwnerLeadsDetail(OwnsSpaceOnly, HallOwnerRoster(Guid.NewGuid()));

        var cut = RenderAsHost(id, tenantId);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Equal(["Hall rules", "Cancel the rental"], dock.AllKeys().Select(k => k.Label).ToArray());
    }

    [Fact]
    public void TheHallOwnersDock_OfARentedClassWhoseRentalIsNotFound_HasNoRentalCancel()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        UseOwnerLeadsDetail(OwnsSpaceOnly, HallOwnerRoster(requestId: null));

        var cut = RenderAsHost(id, tenantId);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Equal(["Hall rules"], dock.AllKeys().Select(k => k.Label).ToArray());
    }

    [Fact]
    public async Task TheRentalCancelKey_OnlyAsks_AndTheStepsConfirmCancelsTheRentalOfThatClass()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var (_, roster) = UseOwnerLeadsDetail(OwnsSpaceOnly, HallOwnerRoster(Guid.NewGuid()));
        var cut = RenderAsHost(id, tenantId);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Cancel the rental").OnClick.InvokeAsync());

        Assert.Empty(roster.RentalsCancelled);
        cut.WaitForAssertion(() => Assert.Contains("Cancel the rental?", cut.Markup));
        Assert.Contains("Марія Бондар", cut.Markup);

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Cancel the rental").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal([id], roster.RentalsCancelled));
    }

    // Brushka's review of #12815: the cancel takes every live class of the teacher in the rented window, and a paid rent is not given back by it.
    [Theory]
    [InlineData(1, true, "The class of this date is cancelled", "The rent already paid is not returned automatically.")]
    [InlineData(2, false, "2 classes in this rental window are cancelled", "The renter is not charged for a rental you cancel.")]
    public async Task TheRentalCancelStep_SaysHowManyClassesGo_AndWhetherThePaidRentComesBack(int classes, bool rentPaid, string classesLine, string moneyLine)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var (_, roster) = UseOwnerLeadsDetail(OwnsSpaceOnly, HallOwnerRoster(Guid.NewGuid(), rentPaid));
        roster.RentalCancelClassCount = classes;
        var cut = RenderAsHost(id, tenantId);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Cancel the rental").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains(classesLine, cut.Markup));
        Assert.Contains(moneyLine, cut.Markup);
        Assert.DoesNotContain(rentPaid ? "is not charged" : "already paid", cut.Markup);
    }

    [Fact]
    public async Task ARentalCancelTheServerWouldRefuse_OpensNoStep_AndSaysSo()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var (_, roster) = UseOwnerLeadsDetail(OwnsSpaceOnly, HallOwnerRoster(Guid.NewGuid()));
        roster.RentalCancelClassCount = null;
        var cut = RenderAsHost(id, tenantId);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Cancel the rental").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("The rental could not be cancelled", cut.Markup));
        Assert.DoesNotContain("Cancel the rental?", cut.Markup);
    }

    [Fact]
    public async Task ARentalTheServerRefuses_StaysOnItsStep_WithTheRefusalSaid()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var (_, roster) = UseOwnerLeadsDetail(OwnsSpaceOnly, HallOwnerRoster(Guid.NewGuid()));
        roster.RentalCancelAnswer = false;
        var cut = RenderAsHost(id, tenantId);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));

        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Cancel the rental").OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Contains("Cancel the rental?", cut.Markup));
        await cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label == "Cancel the rental").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("The rental could not be cancelled", cut.Markup));
        Assert.Contains("Cancel the rental?", cut.Markup);
    }

    [Fact]
    public void TheOwnerLeadsDock_IsTheBoardsThreeKeys_WithNoBack()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());

        var cut = RenderAsHost(id, tenantId);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Equal(["Broadcast", "Edit", "Cancel"], dock.AllKeys().Select(k => k.Label).ToArray());
    }

    [Fact]
    public void ANonHost_IsShownNoHostView_AndTheRosterIsNotAsked()
    {
        Services.AddScoped<FlowOS.Web.Security.IClientPermissionCheck, ClaimsRolePermissionCheck>();
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var (access, roster) = UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());
        var nonHost = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim("tenant_id", tenantId.ToString()),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(nonHost)))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".esv")));
        Assert.Empty(cut.FindAll(".eov"));
        Assert.Equal(1, access.Calls);   // the positive half: it WAS asked, and not holding Host is what kept the host view away
        Assert.Equal(0, roster.Calls);
    }

    // #12188 (owner 04.12) — an editor gets the owner view whatever the stored relation says: «leads AND booked» (R1) and a relation the outbox has not caught up with (R3) used to fall
    // through to the fallback body. The roster is asked once, and its live answer — not the relation — decides.
    [Theory]
    [InlineData(PersonOccurrenceRoles.Teaching)]
    [InlineData(PersonOccurrenceRoles.Teaching | PersonOccurrenceRoles.OwnSpace | PersonOccurrenceRoles.Attending)]
    public void AnyRelationOfAnEditor_GetsTheOwnerView_NotTheFallbackBody(PersonOccurrenceRoles roles)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var (access, roster) = UseOwnerLeadsDetail(new EventAccessResult(roles, EventAccess.For(
            new PersonOccurrence(Guid.NewGuid(), DateTimeOffset.UtcNow, FlowOS.Modules.Scheduling.Domain.ValueObjects.OccurrenceRelationFlags.Leads | FlowOS.Modules.Scheduling.Domain.ValueObjects.OccurrenceRelationFlags.Booked,
                roles.HasFlag(PersonOccurrenceRoles.OwnSpace), false), new EventFacts())), OwnerLeadsRoster());

        var cut = RenderAsHost(id, tenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Empty(cut.FindAll(".ev-hero"));
        Assert.Empty(cut.FindAll(".ev-signup-row"));
        Assert.Equal(1, roster.Calls);
        Assert.Equal(1, access.Calls);
    }

    // #12188 — the roster's live answer decides: Space (the instructor link says she does not lead after all) is still the owner view, without «you lead»; a roster
    // with no space in it is not an editor's view, and the old body stays.
    [Fact]
    public void AnEditorWhoseRosterIsTheSpaces_GetsTheOwnerView_EvenWhenTheRelationSaysSheLeads()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var (_, roster) = UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster(FlowOS.Web.Booking.ClassRosterRole.Space));

        var cut = RenderAsHost(id, tenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Empty(cut.FindAll(".ev-hero"));
        Assert.Equal(1, roster.Calls);
    }

    [Fact]
    public void AnEditorWhoseRosterHasNoSpace_IsDrawnTheFailedRosterState()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var (_, roster) = UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster(FlowOS.Web.Booking.ClassRosterRole.Leader));

        var cut = RenderAsHost(id, tenantId);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=eov-roster-failed]")));
        Assert.Empty(cut.FindAll(".ev-hero"));
        Assert.Equal(1, roster.Calls);   // the positive half: it WAS asked
    }

    // #12188 layer 3 (owner 05.12, D52-X65; board EventStudentActions) — an editor opens a booked row: the contact is read for that booking only when the row is opened, by the host's rule.
    [Fact]
    public void AnEditor_OpensABookedRow_AndTheContactIsReadThenByTheHostsRule()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var roster = OwnerLeadsRoster();
        var client = new FakeClassRosterClient(roster, new FlowOS.Web.Booking.ClassRosterContact("+380671112233", false, Guid.NewGuid()));
        UseFollowerDetail(LeadsOwnClass);
        Services.AddScoped<FlowOS.Web.Booking.IClassRosterClient>(_ => client);

        var cut = RenderAsHost(id, tenantId);
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=eov-row-open]").Count));
        Assert.Empty(client.ContactAsks);   // nothing is read (and audited) before a row is opened

        cut.FindAll("[data-testid=eov-row-open]")[0].Click();

        cut.WaitForAssertion(() => Assert.Equal("tel:+380671112233", cut.Find("[data-testid=eov-act-call]").GetAttribute("href")));
        Assert.Equal([roster.Rows[0].BookingId], client.ContactAsks);
        Assert.Equal([false], client.ContactAsTeacher);
    }

    // D52-X65 item 3 — the host who leads with her Host facet off has the actions too, and the number follows the teacher's rule (DEC-153), not the host's.
    [Fact]
    public void TheHostWhoLeads_WithTheHostFacetOff_HasTheRowActions_AndReadsThePhoneAsTheTeacher()
    {
        var client = new FakeClassRosterClient(OwnerLeadsRoster(FlowOS.Web.Booking.ClassRosterRole.LeaderAndSpace), new FlowOS.Web.Booking.ClassRosterContact(null, true, null));
        var (_, _, _, _, cut) = RenderCannotCome(rosterClient: client);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=eov-row-open]").Count));
        cut.FindAll("[data-testid=eov-row-open]")[0].Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=eov-act-call-hidden]")));
        Assert.Equal([true], client.ContactAsTeacher);
    }

    // A leader in a space she does not host acts on no row: the positive half is the host's test above.
    [Fact]
    public void TheLeaderOfAnotherSpacesClass_HasNoRowActions()
    {
        var client = new FakeClassRosterClient(OwnerLeadsRoster(FlowOS.Web.Booking.ClassRosterRole.Leader));
        var (_, _, _, _, cut) = RenderCannotCome(rosterClient: client);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Equal(2, cut.FindAll("[data-testid=eov-row]").Count);
        Assert.Empty(cut.FindAll("[data-testid=eov-row-open], [data-testid=eov-more-key]"));
    }

    // D52-X65 item 2 — «Скасувати запис» cancels that booking through the roster client (the space's full refund), after a second tap, and the view reads the roster again.
    [Fact]
    public void CancellingABookedRow_CancelsThatBooking_OnTheSecondTap_AndRereadsTheRoster()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var roster = OwnerLeadsRoster();
        var client = new FakeClassRosterClient(roster, new FlowOS.Web.Booking.ClassRosterContact(null, false, null));
        UseFollowerDetail(LeadsOwnClass);
        Services.AddScoped<FlowOS.Web.Booking.IClassRosterClient>(_ => client);

        var cut = RenderAsHost(id, tenantId);
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=eov-row-open]").Count));
        cut.FindAll("[data-testid=eov-row-open]")[1].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=eov-act-cancel]")));

        cut.Find("[data-testid=eov-act-cancel]").Click();
        Assert.Empty(client.Cancelled);
        cut.Find("[data-testid=eov-act-cancel]").Click();

        cut.WaitForAssertion(() => Assert.Equal([roster.Rows[1].BookingId], client.Cancelled));
        cut.WaitForAssertion(() => Assert.Equal(2, client.Calls));
    }

    // D52-X69 (#12188; boards EventMoveStudent, EventStudentActions) — «Перенести» on a booked row: a person with an account is PROPOSED a class (the seat is held, they answer), a client typed in is
    // moved at once, and with the release flag off the row has no such key at all.
    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, Guid Account, Guid Typed) RenderMoveHost(bool flagOn)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var account = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var roster = OwnerLeadsRoster();
        roster = roster with { Rows = [roster.Rows[0] with { ActorId = account }, roster.Rows[1]] };
        UseOwnerLeadsDetail(LeadsOwnClass, roster);
        UseTransfer([new FlowOS.Modules.Scheduling.Application.Queries.AvailableSlotDto(Guid.NewGuid(), "Вечірня віньяса", Upcoming.AddDays(3), Upcoming.AddDays(3).AddHours(1), 12, 6, PriceKopecks: 35000)]);
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            flagOn ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.BookingTransferProposal) : new OffReleaseFlagGate());
        var cut = RenderAsHost(id, tenantId);
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=eov-row-open]").Count));
        return (cut, account, roster.Rows[1].BookingId);
    }

    [Fact]
    public async Task MovingARowOfAPersonWithAnAccount_ProposesTheClass_AndMovesNothingAtOnce()
    {
        var (cut, account, _) = RenderMoveHost(flagOn: true);

        cut.FindAll("[data-testid=eov-row-open]")[0].Click();
        cut.WaitForAssertion(() => cut.Find("[data-testid=eov-act-move]"));
        cut.Find("[data-testid=eov-act-move]").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ev-resched-opt")));
        Assert.Contains("extra", cut.Find(".ev-resched-opt").TextContent);
        cut.Find(".ev-resched-opt").Click();
        await PressDockKeyAsync(cut, "Propose");

        cut.WaitForAssertion(() => Assert.Single(_rescheduleClient!.ProposeCalls));
        Assert.Equal(account, _rescheduleClient!.ProposeCalls[0].Answer);
        Assert.Empty(_rescheduleClient.TransferCalls);
    }

    [Fact]
    public async Task TheMessageTheHostTyped_GoesWithTheProposal()
    {
        var (cut, _, _) = RenderMoveHost(flagOn: true);

        cut.FindAll("[data-testid=eov-row-open]")[0].Click();
        cut.WaitForAssertion(() => cut.Find("[data-testid=eov-act-move]"));
        cut.Find("[data-testid=eov-act-move]").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ev-resched-opt")));
        Assert.Contains("Message:", cut.Find("label[for=ev-move-message]").TextContent);
        Assert.Contains("optional", cut.Find("label[for=ev-move-message]").TextContent);
        cut.Find("[data-testid=move-message]").Input("Заміна залу");
        cut.Find(".ev-resched-opt").Click();
        await PressDockKeyAsync(cut, "Propose");

        cut.WaitForAssertion(() => Assert.Equal("Заміна залу", Assert.Single(_rescheduleClient!.ProposeMessages)));
    }

    [Fact]
    public async Task MovingARowOfAClientTypedIn_KeepsTheImmediateMove_AfterAskingWhetherItWasAgreed()
    {
        var (cut, _, typed) = RenderMoveHost(flagOn: true);

        cut.FindAll("[data-testid=eov-row-open]")[1].Click();
        cut.WaitForAssertion(() => cut.Find("[data-testid=eov-act-move]"));
        cut.Find("[data-testid=eov-act-move]").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ev-resched-opt")));
        Assert.Contains("Have you agreed it with the client?", cut.Find(".ev-step-hint").TextContent);
        cut.Find(".ev-resched-opt").Click();
        await PressDockKeyAsync(cut, "Transfer here");

        cut.WaitForAssertion(() => Assert.Single(_rescheduleClient!.TransferCalls));
        Assert.Equal(typed, _rescheduleClient!.TransferCalls[0].Participants[0].BookingId);
        Assert.Empty(_rescheduleClient.ProposeCalls);
    }

    [Fact]
    public void WithTheReleaseFlagOff_ARowHasNoMoveKey()
    {
        var (cut, _, _) = RenderMoveHost(flagOn: false);

        cut.FindAll("[data-testid=eov-row-open]")[0].Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=eov-act-cancel]")));

        Assert.Empty(cut.FindAll("[data-testid=eov-act-move]"));
    }

    // #12188 layer 4 (D52-X65 item 6, D52-P1; board EventDesk) — «Відмітити оплату на місці» in the 1440 menu of an unpaid seat opens «Прийняти оплату» for THAT booking, with what it owes.
    [Fact]
    public void MarkingAnUnpaidRowPaid_FromTheDeskMenu_OpensTakePaymentForThatBooking()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var roster = OwnerLeadsRoster();
        UseOwnerLeadsDetail(LeadsOwnClass, roster);
        var pay = new FakeWalkInPaymentClient { NextRequest = new FlowOS.Web.Attendance.WalkInPaymentState(FlowOS.Web.Attendance.WalkInPaymentKind.Payable, 30000, HasOnlineRail: false) };
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => pay);

        var cut = RenderAsHost(id, tenantId);
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=eov-more-key]").Count));
        cut.FindAll("[data-testid=eov-more-key]")[1].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=eov-act-pay]")));

        cut.Find("[data-testid=eov-act-pay]").Click();

        cut.WaitForAssertion(() => Assert.Equal("300,00 ₴", cut.Find("input[name='wi-amount']").GetAttribute("value")));
        Assert.Equal(FlowOS.Web.Attendance.ClassPaymentSubject.Booking(roster.Rows[1].BookingId), pay.RequestedSubject);
    }

    [Fact]
    public void TheAddEntry_OpensTheAddStep_ThatHasTheSheetToItself_AndTheViewComesBack()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());

        var cut = RenderAsHost(id, tenantId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov-add")));

        cut.Find(".eov-add").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".eov")));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Back").OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
    }

    // #10770 — a step is its own sheet behind its own board: for the owner whose view is the owner view, no step draws the head, the class card or the price of the old body.
    [Fact]
    public void AStepOfTheOwnerView_DrawsNeitherTheHeadNorTheCardNorThePrice_ButTheContextLine()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());

        var cut = RenderAsHost(id, tenantId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov-add")));
        Assert.Empty(cut.FindAll(".ev-hero"));   // the control: the owner view alone, no old body, before the step too

        cut.Find(".eov-add").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".eov")));
        Assert.Empty(cut.FindAll(".ev-hero"));
        Assert.Empty(cut.FindAll(".ev-where"));
        Assert.Empty(cut.FindAll(".ev-price-head"));
        Assert.Contains("Вечірня віньяса", cut.Find("[data-testid=ev-step-context]").TextContent);
    }

    [Fact]
    public async Task TheBroadcastStepOfTheOwnerView_DrawsOnlyItsOwnSheet_NoHeadNoCardNoPrice()
    {
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true).SetVoidResult();
        Services.AddScoped<FlowOS.Web.Conversations.ISendToBookedClient>(_ => new FakeSendToBooked(withAccount: 2, withoutAccount: 1));
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());
        var cut = RenderAsHost(id, tenantId);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Broadcast"));

        await cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == "Broadcast").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wtb-to-count")));
        Assert.Empty(cut.FindAll(".ev-hero"));
        Assert.Empty(cut.FindAll(".ev-where"));
        Assert.Empty(cut.FindAll(".ev-price-head"));
        Assert.Empty(cut.FindAll("[data-testid=ev-step-context]"));   // the broadcast sheet draws its own class line
        Assert.Equal("Write to the booked", cut.Find(".wtb-title").TextContent);   // the board Broadcast head: its own title and «Назва · день, час»
        Assert.Contains("Вечірня віньяса", cut.Find("[data-testid=wtb-about]").TextContent);
    }

    // #10770 (board EventOwnerPast) — the owner of a class that is over reads the finished owner view with who came, not the old body's list and not the view of a class still to come.
    [Fact]
    public void TheOwnerOfAFinishedClass_ReadsTheFinishedOwnerView_NotTheOldBody()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var begins = Upcoming.AddDays(-30);
        UseClient(new EventDetailViewModel(id, "Вечірня віньяса", begins, begins.AddHours(1), "Простір Дихання", tenantId, "Олена Коваль", null, 12, 2, "BookingOpen", "Світлий зал", 30000));
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());
        _pastClient = new FakePastClassClient(new FlowOS.Web.Profile.PastClassDto(1, [new FlowOS.Web.Profile.PastClassAttendeeDto(Guid.NewGuid(), "Ірина Шевчук", null)]));
        Services.AddScoped<FlowOS.Web.Profile.IPastClassClient>(_ => _pastClient);

        var cut = RenderAsHost(id, tenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=eov-past-strip]")));
        Assert.Empty(cut.FindAll(".ev-hero"));
        Assert.Single(cut.FindAll("[data-testid=eov-came-row]"));
        Assert.Contains("Ірина Шевчук", cut.Find("[data-testid=eov-came-row]").TextContent);
    }

    // ── DEC-255 D21-S1 (#7432, #10377, board EventOwner) — the host's «Замінити» in the leader row, only where ScheduleSlot.ReplaceLeader would accept it ──────────

    // D52-D1 (#10828): from 1024 px the host's «Замінити» is a step of the class sheet, below it the sheet over the class stays; the browser answers once, when the entry is pressed.
    private void TheWindowIsWide(bool wide) =>
        JSInterop.SetupModule($"./js/viewport.js?v={FlowOS.Web.AssetVersion.Current}").Setup<bool>("isAtLeast", 1024).SetResult(wide);

    [Fact]
    public void TheHostsReplaceEntry_OpensTheSheetOfTheReplacement()
    {
        TheWindowIsWide(true);
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());

        var cut = RenderAsHost(id, tenantId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov-replace")));
        Assert.Empty(cut.FindAll(".shs"));
        Assert.Empty(cut.FindAll(".ev-person-replace"));   // one entry, not two: the old body is not drawn under the owner view

        cut.Find(".eov-replace").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shs")));
        // D52-D1 (#10828): a STEP of this sheet — the class's content is gone while it is open, no sheet of its own is drawn, and «‹ title» goes back to the same class.
        Assert.Empty(cut.FindAll(".eov"));
        Assert.Empty(cut.FindAll(".fsh-sheet"));
        Assert.NotEmpty(cut.FindAll("button[name='substitution-up']"));

        cut.Find("button[name='substitution-up']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".eov")));
        Assert.Empty(cut.FindAll(".shs"));
    }

    // The step registers «Назад» as a plain key (a panel's foot drops the Exit role); the round-key drawing of both keys is asserted with the leaders in SubstitutionHostSheetTests.
    [Fact]
    public void TheSubstitutionStep_RegistersBackAsAPlainKeyOfThePanelsFoot()
    {
        TheWindowIsWide(true);
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());
        var cut = RenderAsHost(id, tenantId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov-replace")));
        cut.Find(".eov-replace").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shs")));

        var back = Services.GetRequiredService<ShellDockState>().Current!.Keys![0];
        Assert.Equal("Back", back.Label);
        Assert.NotEqual(DockRoles.Exit, back.Role);
    }

    [Fact]
    public void ThePickedLeader_GivesTheStepAConfirmKeyInThePanelsFoot()
    {
        TheWindowIsWide(true);
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());
        var teacher = FlowOS.Modules.Scheduling.Domain.ValueObjects.StudioInstructorId.New();
        Services.GetRequiredService<ISubstitutionClient>().GetForHostAsync(Arg.Any<PlatformActorId>(), tenantId, id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<SubstitutionSheetView?>(
            new(new SubstitutionOptionsDto(new FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId(id), "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), 14, false, FlowOS.Modules.Scheduling.Domain.ValueObjects.StudioInstructorId.New(), null,
                [new SubstitutionCandidate(teacher, "Олена Коваль", true, null)]), 9)));
        var cut = RenderAsHost(id, tenantId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov-replace")));
        cut.Find(".eov-replace").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shs-leader")));

        cut.Find(".shs-leader").Click();

        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;
        Assert.Equal(["Back", "Ask"], keys.Select(k => k.Label));
        Assert.True(keys[1].Enabled);
    }

    [Fact]
    public void Escape_InTheSubstitutionStep_GoesBackToTheClass()
    {
        TheWindowIsWide(true);
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());
        var cut = RenderAsHost(id, tenantId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov-replace")));
        cut.Find(".eov-replace").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shs")));

        cut.Find(".ev-step").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".eov")));
        Assert.Empty(cut.FindAll(".shs"));
    }

    // The negative half, and the guard against the step spreading to a phone: below 1024 px the entry opens the SHEET over the class — the class stays drawn under it, there is no «‹ title», no step.
    [Fact]
    public void BelowTheDesk_TheReplaceEntryOpensTheSheetOverTheClass_NotAStep()
    {
        TheWindowIsWide(false);
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());
        var cut = RenderAsHost(id, tenantId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov-replace")));

        cut.Find(".eov-replace").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shs")));
        Assert.NotEmpty(cut.FindAll(".fsh-sheet"));
        Assert.NotEmpty(cut.FindAll(".eov"));
        Assert.Empty(cut.FindAll("button[name='substitution-up']"));
        Assert.Equal(DockRoles.Exit, Services.GetRequiredService<ShellDockState>().Current!.Keys!.First().Role);
    }

    [Fact]
    public void AHostWhoNeitherLeadsNorIsBooked_HasTheReplaceEntryOnTheTeachersRow_AndItOpensTheSheet()
    {
        TheWindowIsWide(true);
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var ownsSpaceAlone = AccessFor(PersonOccurrenceRoles.OwnSpace, FlowOS.Modules.Scheduling.Domain.ValueObjects.OccurrenceRelationFlags.None, inOwnSpace: true);
        UseOwnerLeadsDetail(ownsSpaceAlone, null);

        var cut = RenderAsHost(id, tenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov-replace")));
        cut.Find(".eov-replace").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shs")));
        Assert.Empty(cut.FindAll(".ev-hero"));       // the body of the class gives way to the step, here too
        Assert.Empty(cut.FindAll(".fsh-sheet"));
    }

    [Fact]
    public void ALeaderWhoIsNotTheSpace_IsNotOfferedTheReplaceEntry_ThoughTheRosterFailedToLoad()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerLeadsModel(id, tenantId));
        var teachesOnly = AccessFor(PersonOccurrenceRoles.Teaching, FlowOS.Modules.Scheduling.Domain.ValueObjects.OccurrenceRelationFlags.Leads, inOwnSpace: false);
        UseOwnerLeadsDetail(teachesOnly, null);

        var cut = RenderAsHost(id, tenantId);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=eov-roster-failed]")));   // the positive half: the owner view IS drawn, with the failed roster line
        Assert.Empty(cut.FindAll(".ev-hero"));
        Assert.Empty(cut.FindAll(".eov-replace"));
    }

    [Theory]
    [InlineData("Draft", false)]
    [InlineData("Cancelled", false)]
    [InlineData("BookingOpen", true)]
    [InlineData("Paused", false)]
    [InlineData("Alarm", false)]
    public void TheReplaceEntry_FollowsTheStatusAndTheStartOfTheClass(string status, bool started)
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var start = started ? Upcoming.AddDays(-30) : Upcoming;
        UseClient(OwnerLeadsModel(id, tenantId) with { Status = status, StartUtc = start, EndUtc = start.AddHours(1) });
        UseOwnerLeadsDetail(LeadsOwnClass, OwnerLeadsRoster());

        var cut = RenderAsHost(id, tenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        var drawn = cut.FindAll(".eov-replace").Count;
        var expected = !started && status is "BookingOpen" or "Paused" or "Alarm" ? 1 : 0;
        Assert.Equal(expected, drawn);
    }

    // ── Board EventOwnerBooked: the host owns the space and is BOOKED on a class someone else leads (filter «Усі») ───────────────────────

    private static readonly EventAccessResult OwnsSpaceAndBooked = AccessFor(
        PersonOccurrenceRoles.OwnSpace | PersonOccurrenceRoles.Attending,
        FlowOS.Modules.Scheduling.Domain.ValueObjects.OccurrenceRelationFlags.Booked, inOwnSpace: true);

    private FlowOS.Web.Booking.ClassRosterView OwnerBookedRoster(Guid ownBooking, FlowOS.Web.Booking.ClassRosterRole role = FlowOS.Web.Booking.ClassRosterRole.Space) => new(
        role, 12, 2, 0, 2, 0, 0, 60000,
        [
            new FlowOS.Web.Booking.ClassRosterRow(ownBooking, Guid.NewGuid(), "Олена Коваль", false, "Confirmed", null, FlowOS.Web.Components.Shared.BookingPaymentMark.Paid, null, 30000),
            new FlowOS.Web.Booking.ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Ірина Шевчук", true, "Confirmed", null, FlowOS.Web.Components.Shared.BookingPaymentMark.Paid, null, 30000),
        ],
        []);

    private EventDetailViewModel OwnerBookedModel(Guid id, Guid tenantId)
        => new(id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), "Простір Дихання", tenantId, "Марія Бондар", Guid.NewGuid(), 12, 2, "BookingOpen", "Світлий зал", 30000);

    [Fact]
    public void TheHostBookedOnAClassOfHerSpace_SeesTheOwnerBookedView_AndTheDockIsTheHostsThreeKeys()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var booking = Guid.NewGuid();
        UseClient(OwnerBookedModel(id, tenantId), myBooking: booking);
        UseOwnerLeadsDetail(OwnsSpaceAndBooked, OwnerBookedRoster(booking));

        var cut = RenderAsHost(id, tenantId);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Contains("You are booked", cut.Find(".eov-own").TextContent);
        Assert.Contains("Марія Бондар", cut.Find(".eov").TextContent);
        Assert.Empty(cut.FindAll(".ev-hero, .ev-signup-row"));
        // The old body's dock held FOUR keys here (message · edit · cancel · cancel booking) and threw dock.too_many_keys: the own booking is cancelled from the band instead.
        Assert.Equal(["Broadcast", "Edit", "Cancel"], dock.AllKeys().Select(k => k.Label).ToArray());
    }

    [Fact]
    public void TheCancelOnTheBand_OpensTheOwnBookingsCancelStep_WhichHasTheSheetToItself()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var booking = Guid.NewGuid();
        UseClient(OwnerBookedModel(id, tenantId), myBooking: booking);
        UseOwnerLeadsDetail(OwnsSpaceAndBooked, OwnerBookedRoster(booking));

        var cut = RenderAsHost(id, tenantId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov-own-cancel")));

        cut.Find(".eov-own-cancel").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".eov")));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Contains(dock.AllKeys(), k => k.Label == "Back");
    }

    [Fact]
    // #10651 (DEC-377 gap, board EventOwner): the host of the space who neither leads the class nor is booked on it is shown the owner view too — the old body is no longer what she gets.
    public void AHostOfTheSpaceWithNoBooking_SeesTheOwnerView_WithNoOwnBookingBand_AndNotTheOldBody()
    {
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        UseClient(OwnerBookedModel(id, tenantId));
        var (access, roster) = UseOwnerLeadsDetail(AccessFor(PersonOccurrenceRoles.OwnSpace, FlowOS.Modules.Scheduling.Domain.ValueObjects.OccurrenceRelationFlags.None, inOwnSpace: true), OwnerBookedRoster(Guid.NewGuid()));

        var cut = RenderAsHost(id, tenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov")));
        Assert.Empty(cut.FindAll(".ev-hero, .ev-where"));
        Assert.Empty(cut.FindAll(".eov-own"));
        Assert.Equal(1, access.Calls);
        Assert.Equal(1, roster.Calls);
    }

    [Fact]
    public void TheBookingRead_NotTheStoredRelation_DecidesThatTheHostIsBooked()
    {
        // The relation is written by the outbox AFTER the booking, so right after the host added herself it still says «only the space»: her own booking, read with the detail, wins.
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var booking = Guid.NewGuid();
        UseClient(OwnerBookedModel(id, tenantId), myBooking: booking);
        UseOwnerLeadsDetail(AccessFor(PersonOccurrenceRoles.OwnSpace, FlowOS.Modules.Scheduling.Domain.ValueObjects.OccurrenceRelationFlags.None, inOwnSpace: true), OwnerBookedRoster(booking));

        var cut = RenderAsHost(id, tenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".eov-own")));
    }

    // ── #12147 layer 20 (boards DetailSeries, DetailSeriesDates) — «Усі дати ›» of a class of a series ──
    private sealed class FakeSeriesDates(IReadOnlyList<FlowOS.Web.Relationships.SeriesDateRow> rows) : FlowOS.Web.Relationships.ISeriesDatesClient
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyList<FlowOS.Web.Relationships.SeriesDateRow>> GetAsync(Guid slotId, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(rows);
        }
    }

    // The first date is the class on the page while it is still ahead; a past class is not among the dates to book.
    private static IReadOnlyList<FlowOS.Web.Relationships.SeriesDateRow> SeriesOf(int count, Guid? own) =>
        [.. Enumerable.Range(0, count).Select(n => new FlowOS.Web.Relationships.SeriesDateRow(
            n == 0 && own is { } id ? id : Guid.NewGuid(), Upcoming.AddDays(7 * n), Upcoming.AddDays(7 * n).AddHours(1), 12 - n))];

    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, FakeSeriesDates Series) RenderSeriesClass(
        int dates, bool flagOn = true, Guid? myBooking = null, bool past = false)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(flagOn
            ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeek)
            : new OffReleaseFlagGate());
        var id = Guid.NewGuid();
        var series = new FakeSeriesDates(SeriesOf(dates, past ? null : id));
        Services.AddScoped<FlowOS.Web.Relationships.ISeriesDatesClient>(_ => series);
        var start = past ? Upcoming.AddDays(-8) : Upcoming;
        UseClient(new EventDetailViewModel(id, "Вечірня віньяса", start, start.AddHours(1), "My Studio", Guid.NewGuid(), "Марія", null, 12, 1, "BookingOpen", null, null),
            myBooking: myBooking);
        return (RenderAs(id, StudentUser(Guid.NewGuid())), series);
    }

    [Fact]
    public void SeriesClass_ShowsAllDatesLink_AndItOpensTheDatesBy_TheBoard()
    {
        var (cut, series) = RenderSeriesClass(dates: 3);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=esv-series-link]")));
        Assert.Contains("All dates", cut.Find("[data-testid=esv-series-link]").TextContent);
        Assert.Equal(1, series.Calls);

        cut.Find("[data-testid=esv-series-link]").Click();

        var rows = cut.FindAll("[data-testid=ev-series-date]");
        Assert.Equal(3, rows.Count);
        Assert.All(rows, r => Assert.StartsWith("/me/event/", r.GetAttribute("href")));
        Assert.Contains("Dates that still have free places.", cut.Markup);
        Assert.Empty(cut.FindAll(".ev-sdate--more"));
    }

    [Fact]
    public void SeriesDates_ShowFiveRowsThenMore_AndMoreShowsTheRest()
    {
        var (cut, _) = RenderSeriesClass(dates: 8);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=esv-series-link]")));
        cut.Find("[data-testid=esv-series-link]").Click();

        Assert.Equal(5, cut.FindAll("[data-testid=ev-series-date]").Count);
        Assert.Contains("3 more", cut.Find(".ev-sdate--more").TextContent);

        cut.Find(".ev-sdate--more").Click();

        Assert.Equal(8, cut.FindAll("[data-testid=ev-series-date]").Count);
        Assert.Empty(cut.FindAll(".ev-sdate--more"));
    }

    [Fact]
    public void SeriesClass_WithTheFlagOff_AsksNothingAndShowsNoLink()
    {
        var (cut, series) = RenderSeriesClass(dates: 3, flagOn: false);

        cut.WaitForAssertion(() => Assert.Contains("Вечірня віньяса", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid=esv-series-link]"));
        Assert.Equal(0, series.Calls);
    }

    [Fact]
    public void ClassWithOneDateOnly_ShowsNoLink()
    {
        var (cut, series) = RenderSeriesClass(dates: 1);

        cut.WaitForAssertion(() => Assert.Contains("Вечірня віньяса", cut.Markup));
        Assert.Equal(1, series.Calls);
        Assert.Empty(cut.FindAll("[data-testid=esv-series-link]"));
    }

    // #13700 (boards EventStudentBooked, EventStudentBookedPast) — a booked student has the link too, after the class it is the way to the next one; the date already booked is not offered.
    [Theory]
    [InlineData(false, 2, "11 free")]
    [InlineData(true, 1, "12 free")]
    public void ClassTheViewerBooked_AheadOrOver_ShowsTheLink_AndItOpensTheOtherDates(bool past, int dates, string free)
    {
        var (cut, _) = RenderSeriesClass(dates, myBooking: Guid.NewGuid(), past: past);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=esv-series-link]")));
        cut.Find("[data-testid=esv-series-link]").Click();

        Assert.Contains(free, Assert.Single(cut.FindAll("[data-testid=ev-series-date]")).TextContent);
    }

    // #13700 (board EventStudentPast) — the same for somebody who was not on the class that is over.
    [Fact]
    public void PastClassTheViewerDidNotBook_WithOneDateAhead_ShowsTheLink()
    {
        var (cut, _) = RenderSeriesClass(dates: 1, past: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=esv-series-link]")));
    }

    [Fact]
    public void ClassTheViewerBooked_WithNoOtherDate_ShowsNoLink()
    {
        var (cut, _) = RenderSeriesClass(dates: 1, myBooking: Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("Вечірня віньяса", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid=esv-series-link]"));
    }
}
