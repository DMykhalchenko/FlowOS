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

    [Fact]
    public void AnonymousVisitor_RendersSignInRequired_WithReturnUrl()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1));

        var cut = RenderPage(signedIn: false);

        cut.WaitForAssertion(() =>
        {
            var href = cut.Find(".vlb-signin").GetAttribute("href");
            Assert.StartsWith("/account/sign-in?returnUrl=", href);
            Assert.Contains(Uri.EscapeDataString($"/events/{_slotId}/book"), href);
        });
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

    // #6754 - the card follows EventDetail: teacher row with face (initial fallback) + HOST row, start +
    // duration instead of a range, one fill indicator.
    [Fact]
    public void Teacher_WithoutPhoto_ShowsTheInitial_AndTheHostRow()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1), teacher: "Оксана Мельник");

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-teacher")));
        Assert.Equal("Оксана Мельник", cut.Find(".vlb-teacher").TextContent.Trim());
        var face = cut.Find(".vlb-person .vlb-face-slot");
        Assert.Empty(face.QuerySelectorAll("img"));
        Assert.Contains("О", face.TextContent);
        Assert.Single(cut.FindAll(".vlb-person--sub .vlb-face-host"));
    }

    [Fact]
    public void Teacher_WithPhoto_RendersTheMediaImage()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1), teacher: "Оксана Мельник", avatarRef: "faces/oksana.jpg");

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.Contains("/media/faces/oksana.jpg", cut.Find(".vlb-person .vlb-face-slot").InnerHtml));
    }

    [Fact]
    public void NoTeacher_RendersNoTeacherRow_ButTheHostRowStays()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1));

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-person--sub")));
        Assert.Empty(cut.FindAll(".vlb-teacher"));
    }

    [Fact]
    public void Time_IsAStartAndADuration_NeverARange()
    {
        var start = new DateTimeOffset(2030, 10, 4, 8, 0, 0, TimeSpan.Zero);
        _eventDetailClient.Model = MakeModel(tenantId: null, start);

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fef-dur")));
        Assert.Contains("60", cut.Find(".fef-dur").TextContent);
        Assert.Single(cut.FindAll(".fef-when-time"));
        Assert.DoesNotContain("–", cut.Find(".fef").TextContent);
    }

    // #6888 — «Адреса» is a fact row under «Записані»: a link with the geo icon, the standalone place line is gone;
    // «Ціна» is the last row on its own line.
    [Fact]
    public void Address_IsAFactRowUnderTheFill_AsALinkWithTheGeoIcon_AndPriceComesLast()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1)) with { Location = "Парк Шевченка, Київ", PriceKopecks = 15000 };

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fef-addr")));
        var rows = cut.FindAll(".fef > .fef-row");
        Assert.Equal(5, rows.Count);   // start, duration, fill, address, price
        Assert.Contains("fef-row--fill", rows[2].ClassName);
        Assert.Contains("fef-row--addr", rows[3].ClassName);
        Assert.NotNull(rows[4].QuerySelector(".fef-price"));
        var link = cut.Find("a.fef-addr");
        Assert.Contains("google.com/maps", link.GetAttribute("href"));
        Assert.Contains("Парк Шевченка", link.TextContent);
        Assert.NotEmpty(link.QuerySelectorAll("svg"));
        Assert.Empty(cut.FindAll(".vlb-row"));
    }

    [Fact]
    public void NoAddress_RendersNoAddressRow()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1));

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fef")));
        Assert.Empty(cut.FindAll(".fef-addr"));
    }

    [Fact]
    public void PartlyBooked_ShowsSixDotsAndTheRatio()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1));

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll(".ffd-dot").Count));
        Assert.Equal(2, cut.FindAll(".ffd-dot--on").Count);
        Assert.Empty(cut.FindAll(".ffd-full"));
        Assert.NotEmpty(cut.FindAll(".vlb-btn"));
    }

    [Fact]
    public void FullClass_ShowsTheFullTag_InPlaceOfTheDots_AndNoConfirm()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, DateTimeOffset.UtcNow.AddDays(1), booked: 10);

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ffd-full")));
        Assert.Empty(cut.FindAll(".ffd-dot"));
        Assert.Empty(cut.FindAll(".vlb-btn"));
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
