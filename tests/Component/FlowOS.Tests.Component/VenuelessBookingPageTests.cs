// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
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

        // #14115 — the page reads both touches before it books; this browser captured none.
        JSInterop.Setup<FlowOS.Web.Account.AttributionInterop.CapturedAttribution?>("flowosAttribution.get").SetResult(null);
        JSInterop.Setup<FlowOS.Web.Account.AttributionInterop.CapturedAttribution?>("flowosAttribution.getLast").SetResult(null);

        // #7319 3c-2 — the guest's own path: @inject resolves these at component creation whichever state renders. None is exercised unless a test sends a code.
        Services.AddScoped(_ => new SendPhoneVerificationCodeHandler(Substitute.For<IPhoneVerificationCodeRepository>(), Substitute.For<ISmsSender>()));
        Services.AddSingleton(new PublicBookingPhoneStandingRateLimiter(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build()));
        Services.AddScoped(_ => new PublicBookingCircuitClientIp());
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

    // #14158 — the door and the aggregate take no booking once the class has begun, so the page offers none either.
    [Fact]
    public void AClassUnderWay_RendersAlreadyStarted()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero)) with { EndUtc = FutureStart };

        var cut = RenderPage(signedIn: false);

        cut.WaitForAssertion(() => Assert.Contains("already started", cut.Markup, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(cut.FindAll(".vlb-btn"));
    }

    // #14158 (board EventBookCancelled): the link of a cancelled class says so and leads to the other classes, whoever opens it.
    [Theory]
    [InlineData(false, "olena-koval", "/p/olena-koval")]
    [InlineData(true, "olena-koval", "/p/olena-koval")]
    [InlineData(false, null, "/practitioners")]
    public void ACancelledClass_SaysSo_AndOffersNoBooking(bool signedIn, string? profile, string other)
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart, teacher: "Олена Коваль") with
        {
            Status = "Cancelled",
            InstructorProfileSlug = profile,
            PriceKopecks = 35000,
            Location = "Маріїнський парк",
        };

        var cut = RenderPage(signedIn);

        cut.WaitForAssertion(() => Assert.Equal("Cancelled", cut.Find(".vlb-sheet-eyebrow").TextContent));
        Assert.Equal("This class will not take place.", cut.Find(".vlb-sheet-off").TextContent);
        Assert.Contains("Олена Коваль", cut.Find(".vlb-sheet-sub").TextContent);
        Assert.Equal(other, Assert.Single(cut.FindAll(".vlb-btn")).GetAttribute("href"));
        Assert.Empty(cut.FindAll(".vlb-sheet input, .vlb-sheet button, .vlb-sheet-price, .vlb-sheet-place"));
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Paused")]
    public void AClassThatTakesNoBookings_IsNotFound(string status)
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart) with { Status = status };

        var cut = RenderPage(signedIn: false);

        cut.WaitForAssertion(() => Assert.Contains("not found", cut.Markup, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("Ранкова практика в парку", cut.Markup);
    }

    // #7319 3c-1 (EventBook, D52-S12): a guest meets the sheet with «Вже є акаунт? Увійти ›» under the fields.
    [Fact]
    public void AnonymousVisitor_MeetsTheSheetWithTheSignInLine()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);

        var cut = RenderPage(signedIn: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-signin-hint")));
        Assert.Contains("Sign in", cut.Find(".vlb-signin-hint").TextContent);
    }

    [Fact]
    public void SignedInVisitor_Confirm_Calls_BookAsync_WithTheSignedInActor()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        var cut = RenderPage(signedIn: true);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-btn")));

        cut.Find(".vlb-btn").Click();

        cut.WaitForAssertion(() => Assert.True(_bookingClient.BookCalled));
        Assert.Equal(_actorId, _bookingClient.LastActorId!.Value.Value);
        Assert.Equal(_slotId, _bookingClient.LastSlotId);
        cut.WaitForAssertion(() => Assert.Contains("booked", cut.Markup, StringComparison.OrdinalIgnoreCase));
        Assert.Equal((_slotId, _bookingClient.BookingId), Assert.Single(AdConversions.Booked));
    }

    // #14115 — the booking of a signed-in student keeps the link they came by: the message's own first, the teacher's page in an Instagram profile last.
    [Theory]
    [InlineData("link")]
    [InlineData("story")]
    public void SignedInVisitor_Confirm_KeepsWhereTheStudentCameFrom(string mark)
    {
        var first = AttributionInfo.Capture(mark, "flowos", null, null, null, null);
        var last = AttributionInfo.Capture("instagram", "flowos", null, null, null, null);
        var reader = Substitute.For<FlowOS.Web.PlatformServices.IAttributionReader>();
        reader.ReadFirstAsync().Returns(first);
        reader.ReadLastAsync().Returns(last);
        Services.AddSingleton(reader);
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        var cut = RenderPage(signedIn: true);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-btn")));

        cut.Find(".vlb-btn").Click();

        cut.WaitForAssertion(() => Assert.True(_bookingClient.BookCalled));
        Assert.Equal(first, _bookingClient.FirstTouch);
        Assert.Equal(last, _bookingClient.LastTouch);
    }

    // #13771 — and on the confirmation of a class that has no studio.
    [Fact]
    public void SignedInVisitor_AfterBooking_TheQuestionIsPut()
    {
        Services.AddSingleton(AfterBookingQuestionTests.AsksAboutTheTeacher());
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        var cut = RenderPage(signedIn: true);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-btn")));
        Assert.Empty(cut.FindAll("[data-block=after-booking]"));

        cut.Find(".vlb-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-success [data-block=after-booking]")));
    }

    // #7319 3c-1 — the sheet states the teacher under the title, and no teacher line when there is none.
    [Fact]
    public void Teacher_IsStatedUnderTheTitle_AndNoTeacherLineWithoutOne()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart, teacher: "Оксана Мельник");
        var cut = RenderPage(signedIn: true);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-teacher")));
        Assert.Equal("Оксана Мельник", cut.Find(".vlb-teacher").TextContent.Trim());

        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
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
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart) with { Location = "Парк Шевченка, Київ" };
        var cut = RenderPage(signedIn: true);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".vlb-sheet-place")));
        Assert.Contains("Парк Шевченка", cut.Find(".vlb-sheet-place").TextContent);
        Assert.Contains("google.com/maps", cut.Find(".vlb-sheet-place a").GetAttribute("href"));

        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        var without = RenderPage(signedIn: true);
        without.WaitForAssertion(() => Assert.NotEmpty(without.FindAll(".vlb-sheet-title")));
        Assert.Empty(without.FindAll(".vlb-sheet-place"));
    }

    // #7319 3e (EventBook, owner 28.10): the price is a line under the place when one is set, and absent when none is.
    [Fact]
    public void Price_IsALineUnderThePlace_OnlyWhenOneIsSet()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart) with { PriceKopecks = 35000 };
        var cut = RenderPage(signedIn: true);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".vlb-sheet-price")));
        Assert.Contains("350", cut.Find(".vlb-sheet-price").TextContent);
        Assert.Contains("pay in person", cut.Find(".vlb-sheet-price").TextContent);

        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        var without = RenderPage(signedIn: true);
        without.WaitForAssertion(() => Assert.NotEmpty(without.FindAll(".vlb-sheet-title")));
        Assert.Empty(without.FindAll(".vlb-sheet-price"));
    }

    [Fact]
    public void FullClass_ShowsTheFullLine_AndNoConfirm()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart, booked: 10);

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-sheet-full")));
        Assert.Empty(cut.FindAll(".vlb-btn"));
    }

    // A full class is stated first, for a guest as for a signed-in visitor: nobody is invited to sign in for a seat that is not there.
    [Fact]
    public void FullClass_ForAGuest_SaysFull_NotTheSignInLine()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart, booked: 10);

        var cut = RenderPage(signedIn: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-sheet-full")));
        Assert.Empty(cut.FindAll(".vlb-signin-hint"));
    }

    // DEC-457 (#14021): outside the EEA, the UK and Switzerland the switch starts on.
    [Theory]
    [InlineData("UA", "true")]
    [InlineData("PL", "false")]
    public void Guest_FindsTheFollowSwitch_OnOrOff_ByTheCountry(string country, string on)
    {
        UseVisitorCountry(country);
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);

        var cut = RenderPage(signedIn: false);

        cut.WaitForAssertion(() => Assert.Equal(on, cut.Find(".flow-switch").GetAttribute("aria-checked")));
    }

    // DEC-457 item 3: turned off stays off — after the door's refusal, and on the way back from a sign-in.
    [Fact]
    public void ASwitchTurnedOff_StaysOff_AfterTheDoorsRedirect()
    {
        UseVisitorCountry("UA");
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        Services.GetRequiredService<NavigationManager>().NavigateTo(
            $"/events/{_slotId}/book?guestPhone=%2B380671237099&guestName=Ada&guestError=create_failed&guestNews=off");

        var cut = RenderPage(signedIn: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-guest-error")));
        Assert.Equal("false", cut.Find(".flow-switch").GetAttribute("aria-checked"));
    }

    [Fact]
    public void ASwitchTurnedOff_ComesBackOff_FromTheSignInWays()
    {
        UseVisitorCountry("UA");
        // What the sheet of sign-in ways asks for as it opens.
        Services.AddSingleton<Microsoft.AspNetCore.Authentication.IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.AddSingleton(Microsoft.Extensions.Options.Options.Create(new FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions()));
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        var cut = RenderPage(signedIn: false);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".flow-switch")));

        cut.Find(".flow-switch").Click();
        cut.Find(".vlb-signin-hint").Click();

        var back = $"/events/{_slotId}/book?guestNews=off";
        Assert.Equal($"/account/sign-in?method=email&returnUrl={Uri.EscapeDataString(back)}", cut.Find("a.ws-row[href*='method=email']").GetAttribute("href"));
    }

    // #7319 3c-2 (EventBook, D52-S12): the guest's own path — name and phone, the sign-in line, the follow switch off where no country is known, the consent line naming the
    // teacher, and one action; the follow is consent by an explicit action (D28).
    [Fact]
    public void Guest_MeetsNameAndPhone_TheFollowSwitchOff_TheConsentLineNamingTheTeacher_AndOneAction()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart, teacher: "Марія Бондар");

        var cut = RenderPage(signedIn: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=phone]")));
        Assert.Single(cut.FindAll("input[name=fullname]"));
        Assert.Equal("false", cut.Find(".flow-switch").GetAttribute("aria-checked"));
        Assert.Contains("Марія Бондар", cut.Find(".vlb-consent").TextContent);
        Assert.Single(cut.FindAll(".vlb-btn"));
    }

    [Fact]
    public void FollowSwitch_TurnsOnAndOff_OnATap()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        var cut = RenderPage(signedIn: false);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".flow-switch")));

        cut.Find(".flow-switch").Click();
        Assert.Equal("true", cut.Find(".flow-switch").GetAttribute("aria-checked"));

        cut.Find(".flow-switch").Click();
        Assert.Equal("false", cut.Find(".flow-switch").GetAttribute("aria-checked"));
    }

    // A phone that is not a phone is refused on the sheet, before any code or standing question.
    [Fact]
    public void Guest_WithAPhoneThatIsNotAPhone_SeesTheRefusal_AndStaysOnThePhoneStep()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        var cut = RenderPage(signedIn: false);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=phone]")));
        cut.Find("input[name=phone]").Change("12");

        cut.Find(".vlb-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-guest-error")));
        Assert.NotEmpty(cut.FindAll("input[name=phone]"));
        Assert.Empty(cut.FindAll("input[name=Code]"));
    }

    // The door's redirect after a refusal brings the phone, the name, the switch and the reason back onto the sheet.
    [Fact]
    public void TheDoorsRedirect_RestoresThePhoneNameSwitchAndReason()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        Services.GetRequiredService<NavigationManager>().NavigateTo(
            $"/events/{_slotId}/book?guestPhone=%2B380671237099&guestName=Ada&guestError=create_failed&guestNews=true");

        var cut = RenderPage(signedIn: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-guest-error")));
        Assert.Equal("+380671237099", cut.Find("input[name=phone]").GetAttribute("value"));
        Assert.Equal("Ada", cut.Find("input[name=fullname]").GetAttribute("value"));
        Assert.Equal("true", cut.Find(".flow-switch").GetAttribute("aria-checked"));
    }

    // DEC-282 item 3 (D28-C1) — a wrong code spent one try, not the code: the redirect lands on the code step with the tries that are left, and the resend control.
    [Fact]
    public void TheDoorsWrongCodeRedirect_RestoresTheCodeStep_WithTheTriesThatAreLeft()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        Services.GetRequiredService<NavigationManager>().NavigateTo(
            $"/events/{_slotId}/book?guestPhone=%2B380671237099&guestName=Ada&guestError=auth.phone_otp_incorrect&guestAttemptsLeft=2");

        var cut = RenderPage(signedIn: false);

        cut.WaitForAssertion(() => Assert.Contains("Code doesn't match · 2 attempts left", cut.Find(".vlb-guest-error").TextContent, StringComparison.Ordinal));
        Assert.Single(cut.FindAll("input[name=Code]"));
        Assert.Empty(cut.FindAll("input[name=phone]"));
        Assert.False(cut.Find("button.vlb-btn").HasAttribute("disabled"));
        Assert.Single(cut.FindAll(".pcr-btn"));
    }

    [Fact]
    public void TheDoorsWrongCodeRedirect_WithNoTriesLeft_LocksTheConfirm()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        Services.GetRequiredService<NavigationManager>().NavigateTo(
            $"/events/{_slotId}/book?guestPhone=%2B380671237099&guestName=Ada&guestError=auth.phone_otp_incorrect&guestAttemptsLeft=0");

        var cut = RenderPage(signedIn: false);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name=Code]")));
        Assert.True(cut.Find("button.vlb-btn").HasAttribute("disabled"));
    }

    // Back from the door with the seat made: a signed-in visitor on `?booked=` sees the confirmation.
    [Fact]
    public void SignedIn_OnTheDoorsBookedRedirect_SeesTheConfirmation()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/events/{_slotId}/book?booked={Guid.NewGuid()}");

        var cut = RenderPage(signedIn: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-success")));
        Assert.Empty(cut.FindAll(".vlb-btn"));
    }

    // The scrim and the «×» lead back to the teacher's page when she has one, else the catalogue.
    [Fact]
    public void ScrimAndClose_LeadToTheTeachersPage_ElseTheCatalogue()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart) with { InstructorProfileSlug = "oksana" };
        var cut = RenderPage(signedIn: true);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".vlb-sheet-scrim")));
        Assert.Equal("/p/oksana", cut.Find(".vlb-sheet-scrim").GetAttribute("href"));
        Assert.Equal("/p/oksana", cut.Find(".vlb-sheet-close").GetAttribute("href"));
        // Below 1024 the «×» is hidden and the scrim is the only way out, so it stays a named, focusable link.
        Assert.Equal("Close", cut.Find(".vlb-sheet-scrim").GetAttribute("aria-label"));
        Assert.Null(cut.Find(".vlb-sheet-scrim").GetAttribute("tabindex"));

        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart);
        var without = RenderPage(signedIn: true);
        without.WaitForAssertion(() => Assert.NotEmpty(without.FindAll(".vlb-sheet-scrim")));
        Assert.Equal("/practitioners", without.Find(".vlb-sheet-scrim").GetAttribute("href"));
    }

    // A date no clock will reach during a run — the page compares it with the real clock, and a test that reads the real clock fails when the clock moves (epic #8540).
    private static readonly DateTimeOffset FutureStart = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);

    // #11351: the page links the card its endpoint source accepts — the venue-less id, the hash of what the card shows — a confidential class (next test) links none.
    [Fact]
    public void PublicClass_PrintsTheLinkCardOfItsBareId()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart, teacher: "Оксана") with { InstructorProfileSlug = "oksana" };
        var cut = RenderPageWithHead();

        cut.WaitForAssertion(() =>
        {
            var card = cut.Find("meta[property='og:image']").GetAttribute("content")!;
            Assert.Contains("/og/event/" + _eventDetailClient.Model!.SlotId.ToString("D") + "-", card);
            Assert.EndsWith(".png", card);
            Assert.Equal(card, cut.Find("meta[name='twitter:image']").GetAttribute("content"));
            Assert.Equal("summary_large_image", cut.Find("meta[name='twitter:card']").GetAttribute("content"));
        });
    }

    [Fact]
    public void ConfidentialClass_PrintsNoLinkCard()
    {
        _eventDetailClient.Model = MakeModel(tenantId: null, FutureStart) with { Confidential = true };
        var hidden = RenderPageWithHead();

        hidden.WaitForAssertion(() => Assert.Contains("vlb-sheet", hidden.Markup, StringComparison.Ordinal));
        Assert.Empty(hidden.FindAll("meta[property='og:image']"));
    }

    private IRenderedComponent<IComponent> RenderPageWithHead()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));
        return Render(builder =>
        {
            builder.OpenComponent<Microsoft.AspNetCore.Components.Web.HeadOutlet>(0);
            builder.CloseComponent();
            builder.OpenComponent<CascadingValue<Task<AuthenticationState>>>(1);
            builder.AddComponentParameter(2, nameof(CascadingValue<Task<AuthenticationState>>.Value), authState);
            builder.AddComponentParameter(3, nameof(CascadingValue<Task<AuthenticationState>>.ChildContent), (RenderFragment)(inner =>
            {
                inner.OpenComponent<VenuelessBookingPage>(0);
                inner.AddComponentParameter(1, nameof(VenuelessBookingPage.SlotId), _slotId);
                inner.CloseComponent();
            }));
            builder.CloseComponent();
        });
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

        public Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, BookingPayTiming timing, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BookingPayFlow> GetBookingPayFlowAsync(Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasUsableMembershipAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<RegisterOutcome> JoinWaitlistAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Guid?> GetMyBookingIdAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<(bool IsTrial, bool IsDiscounted)> IsMyBookingTrialAsync(Guid slotId, Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CancelOutcome> CancelAsync(Guid slotId, Guid bookingId, string reasonCode, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<TrialEligibility> GetTrialEligibilityAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BookingPaymentState?> GetBookingPaymentStateAsync(Guid slotId, Guid bookingId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<OnlineCheckoutResult?> InitiateBookingPaymentAsync(Guid slotId, Guid bookingId, PlatformActorId actor, string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<OnlineCheckoutResult?> InitiateGuestBookingPaymentAsync(string token, string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken ct)
            => Task.FromResult<OnlineCheckoutResult?>(null);
        public Task<FlowOS.Web.Practitioner.PractitionerCalendarConflictDto?> GetCalendarConflictAsync(Guid slotId, PlatformActorId instructorActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeVenuelessBookingClient : IVenuelessBookingClient
    {
        public Guid BookingId { get; } = Guid.NewGuid();
        public bool BookCalled { get; private set; }
        public PlatformActorId? LastActorId { get; private set; }
        public Guid? LastSlotId { get; private set; }
        public AttributionInfo? FirstTouch { get; private set; }
        public AttributionInfo? LastTouch { get; private set; }

        public Task<FlowOS.Modules.Booking.Application.Queries.VenuelessBookingDto> BookAsync(Guid slotId, PlatformActorId actorId, BookingAuthor author, FlowOS.BuildingBlocks.Domain.Attribution.AttributionInfo? attribution, CancellationToken cancellationToken, FlowOS.Modules.Booking.Domain.ValueObjects.ConsentRecord? consent = null, FlowOS.BuildingBlocks.Domain.Attribution.AttributionInfo? lastTouch = null, string? studentNote = null, FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode? attendanceMode = null)
        {
            BookCalled = true;
            LastActorId = actorId;
            LastSlotId = slotId;
            FirstTouch = attribution;
            LastTouch = lastTouch;
            return Task.FromResult(new FlowOS.Modules.Booking.Application.Queries.VenuelessBookingDto(
                BookingId, actorId.Value, slotId, "Confirmed", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }
    }
}
