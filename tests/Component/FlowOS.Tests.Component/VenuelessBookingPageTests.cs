// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6523 Part 3 — the missing UI caller of POST /venueless-events/{slotId}/book. Component (bUnit)
// coverage: not-found for a tenant-scoped or missing slot, sign-in-required for an anonymous visitor,
// already-started, and a successful booking calling IVenuelessBookingClient with the signed-in actor.
public sealed class VenuelessBookingPageTests : FlowOSTestContext
{
    private readonly FakeEventDetailClient _eventDetailClient = new();
    private readonly FakeVenuelessBookingClient _bookingClient = new();
    private readonly Guid _slotId = Guid.NewGuid();
    private readonly Guid _actorId = Guid.NewGuid();

    public VenuelessBookingPageTests()
    {
        Services.AddSingleton<IEventDetailClient>(_eventDetailClient);
        Services.AddSingleton<IVenuelessBookingClient>(_bookingClient);
    }

    [Fact]
    public void NullModel_RendersNotFound()
    {
        _eventDetailClient.Model = null;

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.Contains("not found", cut.Markup, StringComparison.OrdinalIgnoreCase));
    }

    // A tenant-scoped slot's link landing here is a wrong link, not a different case to render —
    // matches VenuelessBookingEndpoints.cs's own booking.not_a_venueless_slot refusal.
    [Fact]
    public void TenantScopedModel_RendersNotFound()
    {
        _eventDetailClient.Model = MakeModel(TenantId.New().Value, DateTimeOffset.UtcNow.AddDays(1));

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.Contains("not found", cut.Markup, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void BegunClass_RendersAlreadyStarted()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddHours(-2));

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.Contains("already started", cut.Markup, StringComparison.OrdinalIgnoreCase));
    }

    // #7319 3c-1 (EventBook, D52-S12): a guest meets the sheet with «Вже є акаунт? Увійти ›» and no booking key — the phone-and-code
    // path of a guest is layer 3c-2.
    [Fact]
    public void AnonymousVisitor_MeetsTheSheetWithTheSignInLine_AndNoBookingKey()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1));

        var cut = RenderPage(signedIn: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-signin-hint")));
        Assert.Contains("Sign in", cut.Find(".vlb-signin-hint").TextContent);
        Assert.Empty(cut.FindAll(".vlb-btn"));
    }

    [Fact]
    public void SignedInVisitor_Confirm_Calls_BookAsync_WithTheSignedInActor()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1));
        var cut = RenderPage(signedIn: true);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-btn")));

        cut.Find(".vlb-btn").Click();

        cut.WaitForAssertion(() => Assert.True(_bookingClient.BookCalled));
        Assert.Equal(_actorId, _bookingClient.LastActorId!.Value.Value);
        Assert.Equal(_slotId, _bookingClient.LastSlotId);
        cut.WaitForAssertion(() => Assert.Contains("booked", cut.Markup, StringComparison.OrdinalIgnoreCase));
    }

    // #7319 3c-1 — the sheet states the teacher under the title, and no teacher line when there is none.
    [Fact]
    public void Teacher_IsStatedUnderTheTitle_AndNoTeacherLineWithoutOne()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1), teacher: "Оксана Мельник");
        var cut = RenderPage(signedIn: true);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-teacher")));
        Assert.Equal("Оксана Мельник", cut.Find(".vlb-teacher").TextContent.Trim());

        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1));
        var without = RenderPage(signedIn: true);
        without.WaitForAssertion(() => Assert.NotEmpty(without.FindAll(".vlb-sheet-title")));
        Assert.Empty(without.FindAll(".vlb-teacher"));
    }

    // D19-R2: the time is a range on the sheet (the board's, unlike the card's start-and-duration).
    [Fact]
    public void Time_IsARange_OnTheSheet()
    {
        var start = new DateTimeOffset(2030, 10, 4, 8, 0, 0, TimeSpan.Zero);
        _eventDetailClient.Model = MakeModel(tenantId: null, start);

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-sheet-time")));
        Assert.Contains("–", cut.Find(".vlb-sheet-time").TextContent);
    }

    [Fact]
    public void Place_IsALineWithItsRoute_AndNoPlaceLineWithoutAnAddress()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1)) with { Location = "Парк Шевченка, Київ" };
        var cut = RenderPage(signedIn: true);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".vlb-sheet-place")));
        Assert.Contains("Парк Шевченка", cut.Find(".vlb-sheet-place").TextContent);
        Assert.Contains("google.com/maps", cut.Find(".vlb-sheet-place a").GetAttribute("href"));

        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1));
        var without = RenderPage(signedIn: true);
        without.WaitForAssertion(() => Assert.NotEmpty(without.FindAll(".vlb-sheet-title")));
        Assert.Empty(without.FindAll(".vlb-sheet-place"));
    }

    // #7319 3e (EventBook, owner 28.10): the price is a line under the place when one is set, and absent when none is.
    [Fact]
    public void Price_IsALineUnderThePlace_OnlyWhenOneIsSet()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1)) with { PriceKopecks = 35000 };
        var cut = RenderPage(signedIn: true);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".vlb-sheet-price")));
        Assert.Contains("350", cut.Find(".vlb-sheet-price").TextContent);
        Assert.Contains("pay in person", cut.Find(".vlb-sheet-price").TextContent);

        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1));
        var without = RenderPage(signedIn: true);
        without.WaitForAssertion(() => Assert.NotEmpty(without.FindAll(".vlb-sheet-title")));
        Assert.Empty(without.FindAll(".vlb-sheet-price"));
    }

    [Fact]
    public void FullClass_ShowsTheFullLine_AndNoConfirm()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1), booked: 10);

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-sheet-full")));
        Assert.Empty(cut.FindAll(".vlb-btn"));
    }

    // A full class is stated first, for a guest as for a signed-in visitor: nobody is invited to sign in for a seat that is not there.
    [Fact]
    public void FullClass_ForAGuest_SaysFull_NotTheSignInLine()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1), booked: 10);

        var cut = RenderPage(signedIn: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-sheet-full")));
        Assert.Empty(cut.FindAll(".vlb-signin-hint"));
    }

    // The scrim and the «×» lead back to the teacher's page when she has one, else the catalogue.
    [Fact]
    public void ScrimAndClose_LeadToTheTeachersPage_ElseTheCatalogue()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1)) with { InstructorProfileSlug = "oksana" };
        var cut = RenderPage(signedIn: true);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-sheet-scrim")));
        Assert.Equal("/p/oksana", cut.Find(".vlb-sheet-scrim").GetAttribute("href"));
        Assert.Equal("/p/oksana", cut.Find(".vlb-sheet-close").GetAttribute("href"));
        // Below 1024 the «×» is hidden and the scrim is the only way out, so it stays a named, focusable link.
        Assert.Equal("Close", cut.Find(".vlb-sheet-scrim").GetAttribute("aria-label"));
        Assert.Null(cut.Find(".vlb-sheet-scrim").GetAttribute("tabindex"));

        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1));
        var without = RenderPage(signedIn: true);
        without.WaitForAssertion(() => Assert.NotEmpty(without.FindAll(".vlb-sheet-scrim")));
        Assert.Equal("/discover", without.Find(".vlb-sheet-scrim").GetAttribute("href"));
    }

    private static EventDetailViewModel MakeModel(
        Guid? tenantId, DateTimeOffset startUtc, string teacher = "", string? avatarRef = null, int booked = 3) => new(
        SlotId: Guid.NewGuid(),
        Title: "Ранкова практика в парку",
        StartUtc: startUtc,
        EndUtc: startUtc.AddHours(1),
        StudioName: string.Empty,
        TenantId: tenantId,
        InstructorDisplayName: teacher,
        InstructorActorId: null,
        Capacity: 10,
        Booked: booked,
        Status: "BookingOpen",
        HallName: null,
        PriceKopecks: null,
        TeacherAvatarRef: avatarRef);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(bool signedIn)
    {
        var user = signedIn
            ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, _actorId.ToString())], "test"))
            : new ClaimsPrincipal(new ClaimsIdentity());
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<VenuelessBookingPage>(cps => cps.Add(p => p.SlotId, _slotId)));
    }

    private sealed class FakeEventDetailClient : IEventDetailClient
    {
        public EventDetailViewModel? Model { get; set; }

        public Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken cancellationToken) => Task.FromResult(Model);

        public Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, string email, BookingPayTiming timing, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BookingPayFlow> GetBookingPayFlowAsync(Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasUsableMembershipAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<RegisterOutcome> JoinWaitlistAsync(Guid slotId, PlatformActorId actor, string email, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Guid?> GetMyBookingIdAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<(bool IsTrial, bool IsDiscounted)> IsMyBookingTrialAsync(Guid slotId, Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CancelOutcome> CancelAsync(Guid slotId, Guid bookingId, string reasonCode, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<TrialEligibility> GetTrialEligibilityAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BookingPaymentState?> GetBookingPaymentStateAsync(Guid slotId, Guid bookingId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<OnlineCheckoutResult?> InitiateBookingPaymentAsync(Guid slotId, Guid bookingId, PlatformActorId actor, string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Web.Practitioner.PractitionerCalendarConflictDto?> GetCalendarConflictAsync(Guid slotId, PlatformActorId instructorActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeVenuelessBookingClient : IVenuelessBookingClient
    {
        public bool BookCalled { get; private set; }
        public PlatformActorId? LastActorId { get; private set; }
        public Guid? LastSlotId { get; private set; }

        public Task<FlowOS.Modules.Booking.Application.Queries.VenuelessBookingDto> BookAsync(Guid slotId, PlatformActorId actorId, CancellationToken cancellationToken)
        {
            BookCalled = true;
            LastActorId = actorId;
            LastSlotId = slotId;
            return Task.FromResult(new FlowOS.Modules.Booking.Application.Queries.VenuelessBookingDto(
                Guid.NewGuid(), actorId.Value, slotId, "Confirmed", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }
    }
}
