using System.Security.Claims;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Bunit;
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Application.Ports;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Web.Booking;
using FlowOS.Web.Telegram;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #3767 — the public booking page's pre-confirm price must read the amount the order will actually be
// billed at. A Discounted-mode trial newcomer's order is provisioned at TrialEligibility.DiscountedPriceKopecks
// (see ConfirmAsync / TrialEligibilityLookupTests), but before this fix the page's own price line was sourced
// from Slot.PriceKopecks — the class's full price — so a newcomer decided whether to book off a number the
// order never charged.
public sealed class BookingPageTests : FlowOSTestContext
{
    static BookingPageTests() => BookingPage.ResumeOrderPollInterval = TimeSpan.Zero;

    private static readonly Guid SlotId = Guid.NewGuid();
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly Guid ActorId = Guid.NewGuid();
    private const string Discipline = "hatha-yoga";
    private const long FullPriceKopecks = 35_000;   // 350 ₴
    private const long DiscountedPriceKopecks = 10_000; // 100 ₴

    private static ClaimsPrincipal StudentUser() => new(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, ActorId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, ActorId.ToString()),
            new Claim(ClaimTypes.Email, "student@example.com"),
        ], "test"));

    private static ClaimsPrincipal AnonymousUser() => new(new ClaimsIdentity());

    // #6230 — every text the guest form's send step dispatches; "no code sent" is read off this.
    private readonly ISmsSender _sms = CapturingSms();

    private static ISmsSender CapturingSms()
    {
        var sms = Substitute.For<ISmsSender>();
        sms.IsConfigured.Returns(true);
        sms.SendAsync(Arg.Any<SmsMessage>(), Arg.Any<CancellationToken>()).Returns(true);
        return sms;
    }

    // #4564 — GenerateLiqPayCheckoutHandler's entitlement gate. Always-Pro, since none of these tests are
    // about the gate itself; they predate it and exercise the booking flow around the checkout call.
    private static IProEntitlementQuery AlwaysProEntitlement()
    {
        var entitlements = Substitute.For<IProEntitlementQuery>();
        entitlements.IsProAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(true);
        entitlements.IsProAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(true);
        return entitlements;
    }

    // #6178 — CreateBookingHandler runs its whole decision inside the slot capacity lock; an unconfigured
    // substitute would skip that work and hand back a null booking instead of running it.
    private IBookingRepository PassThroughBookingRepository()
    {
        var bookings = Substitute.For<IBookingRepository>();
        // DEC-282 — a class whose seats are all taken: the confirmed count the capacity check and the queue's «at capacity» both read.
        if (_confirmedSeats is { } seats)
            bookings.CountConfirmedForSlotAsync(Arg.Any<TenantId>(), Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(), Arg.Any<CancellationToken>()).Returns(seats);
        bookings.ExecuteUnderSlotCapacityLockAsync(
                Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(),
                Arg.Any<Func<CancellationToken, Task<BookingDto>>>(),
                Arg.Any<CancellationToken>())
            .Returns(ci => ci.Arg<Func<CancellationToken, Task<BookingDto>>>()(ci.Arg<CancellationToken>()));
        // The queue join runs under the same lock and returns its own DTO.
        bookings.ExecuteUnderSlotCapacityLockAsync(
                Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(),
                Arg.Any<Func<CancellationToken, Task<WaitlistDto>>>(),
                Arg.Any<CancellationToken>())
            .Returns(ci => ci.Arg<Func<CancellationToken, Task<WaitlistDto>>>()(ci.Arg<CancellationToken>()));
        _bookingRepository = bookings;
        return bookings;
    }

    private IBookingRepository? _bookingRepository;

    private bool _asksConsentAgain;

    private sealed class FixedConsentStanding(bool asksAgain) : IPlatformConsentStanding
    {
        public Task<bool> AsksAgainAsync(PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult(asksAgain);
    }

    // The platform terms and policy in force when the test runs: terms v3, policy v2.
    private static IPlatformConsentResolver ConsentInForce()
    {
        var resolver = Substitute.For<IPlatformConsentResolver>();
        resolver.ResolveAsync(Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.ConsentChannel>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(ci => new FlowOS.Modules.Booking.Domain.ValueObjects.ConsentRecord(3, 2, ci.ArgAt<DateTimeOffset>(1), ci.ArgAt<FlowOS.Modules.Booking.Domain.ValueObjects.ConsentChannel>(0)));
        return resolver;
    }

    private int? _confirmedSeats;
    private int _queuedAhead;
    private IWaitlistRepository? _waitlistRepository;

    private IWaitlistRepository WaitlistRepository()
    {
        if (_waitlistRepository is not null)
            return _waitlistRepository;

        _waitlistRepository = Substitute.For<IWaitlistRepository>();
        _waitlistRepository.CountQueuedForSlotAsync(Arg.Any<TenantId>(), Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(), Arg.Any<CancellationToken>())
            .Returns(_ => _queuedAhead);
        return _waitlistRepository;
    }

    // #3794 — the only services a component's @inject properties strictly need registered are the ones
    // resolved by DI at construction; a NotFound/AlreadyStarted/redirect render never calls any of the
    // Ready-state handlers, so NotSupportedException-throwing fakes are enough to prove they're never hit.
    private static readonly StudioNapProfile Nap = new("Demo Studio", "Khreshchatyk 1", "Kyiv", null, null);

    // #7319 3d — the booking page stands over the space's own page (StudioPublicHomePage), whose clients a test of the sheet does not exercise:
    // a studio that is not there renders its not-found block, which is all these tests need beneath the sheet.
    // K14 B4 (#9877): the plans the space publishes — null leaves the home client answering nothing.
    // Default: one active plan that covers a group class, so the guest sheet offers its membership way; a test of the missing way sets its own.
    private IReadOnlyList<FlowOS.Modules.Memberships.Application.Queries.MembershipPlanDto>? _plans =
        [new(Guid.Parse("00000000-0000-4000-8000-000000000e01"), "Standard", 8, false, 30, 190_000, IsActive: true)];

    private void AddSpacePageServices()
    {
        var home = Substitute.For<IStudioPublicHomeClient>();
        if (_plans is not null)
            home.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(new StudioPublicHome("Demo Studio", "demo", null, null, null, null, [], [], _plans));
        Services.AddSingleton(home);
        Services.AddSingleton(Substitute.For<FlowOS.Web.Student.IFollowClient>());
        Services.AddSingleton(Substitute.For<FlowOS.Web.ContentHub.IPublicContentClient>());
        Services.AddScoped<IBookingPersonalLinkClient>(_ => new FakePersonalLinkClient());
    }

    private (IRenderedComponent<BookingPage> Cut, NavigationManager Nav) RenderWithLookup(
        PublicSlotLookup lookup, ClaimsPrincipal user, string? startUri = null,
        IEventDetailClient? eventDetail = null, IPaymentProviderConnectionsClient? payments = null,
        IClientRepository? clientRepository = null, IBookingRepository? bookingLookup = null,
        StudioNapProfile? napProfile = null, bool interactive = true,
        IsActorSlotInstructorHandler? slotInstructor = null, ITenantStatusQuery? tenantStatus = null,
        IPhoneVerificationCodeRepository? phoneCodes = null, IMembershipRepository? guestMemberships = null)
    {
        AddSpacePageServices();
        // #9152 — the Telegram row of the sheet of ways is behind this flag; the tests of that row are the lit path (last registration wins).
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.AccountTelegramSignIn));
        Services.AddSingleton<Microsoft.AspNetCore.Authentication.IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.AddSingleton<Microsoft.Extensions.Options.IOptions<FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions>>(
            Microsoft.Extensions.Options.Options.Create(_botConfigured
                ? new FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions
                {
                    BotToken = "t",
                    WebhookToken = "w",
                    WebhookSecret = "s",
                    BotUsername = "flowos_bot",
                }
                : new FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions()));
        Services.AddSingleton<IPublicScheduleClient>(new FixedLookupScheduleClient(lookup, napProfile));
        Services.AddScoped<IEventDetailClient>(_ => eventDetail ?? new NoResumeEventDetailClient());
        Services.AddSingleton(payments ?? new ConnectedOptionalPayments());
        Services.AddScoped<ITenantStatusQuery>(_ => tenantStatus ?? Substitute.For<ITenantStatusQuery>());

        var policies = Substitute.For<ITenantTrialPolicyRepository>();
        policies.FindByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(_trialPolicy);
        var bookings = Substitute.For<IBookingRepository>();
        var slots = Substitute.For<IScheduleSlotRepository>();
        Services.AddScoped(_ => new TrialEligibilityLookup(new GetTrialClassPolicyQueryHandler(policies), bookings, slots, new FlowOS.Modules.Attendance.Application.Queries.GetAttendedSlotIdsBySubjectInTenantQueryHandler(Substitute.For<FlowOS.Modules.Attendance.Application.Queries.IActOccurrenceRepository>()), Substitute.For<FlowOS.Modules.CRM.Application.Queries.IClientRepository>()));

        var clients = clientRepository ?? Substitute.For<IClientRepository>();
        Services.AddScoped(_ => clients);
        Services.AddScoped<IPaymentPayerResolver>(_ => new PaymentPayerResolver(clients));
        Services.AddScoped<BookingCouponCharge>();
        Services.AddSingleton(Substitute.For<IBookingRepository>());
        Services.AddSingleton(Substitute.For<IDiscountCouponRepository>());
        Services.AddScoped(sp => new ResolveOrCreateLinkedClientHandler(sp.GetRequiredService<IClientRepository>()));
        Services.AddScoped<FlowOS.Web.Booking.ILinkedClientCommandLookup>(_ => new FixedLinkedClientCommandLookup());
        // #6215 — the guest booking form's own commands. Never exercised by a test that doesn't click
        // "Send code" or submit the OTP step, but @inject resolves every property at component creation
        // regardless of which BookState renders, so every render needs these registered.
        Services.AddScoped(sp => new ResolveOrCreateUnlinkedClientHandler(sp.GetRequiredService<IClientRepository>()));
        Services.AddScoped(sp => new FlowOS.Modules.CRM.Application.Commands.GiveMarketingConsentHandler(sp.GetRequiredService<IClientRepository>(), TimeProvider.System));
        Services.AddScoped(_ => new SendPhoneVerificationCodeHandler(Substitute.For<IPhoneVerificationCodeRepository>(), _sms));
        Services.AddScoped(_ => new VerifyPhoneVerificationCodeHandler(
            phoneCodes ?? Substitute.For<IPhoneVerificationCodeRepository>(), Substitute.For<IAccountPhoneConfirmation>()));
        // #6246 — the standing-lookup rate limiter + the circuit's captured IP; @inject resolves both at
        // component creation regardless of state, same reasoning as the guest-form commands above. An
        // empty in-memory config leaves the limiter's own defaults (Enabled=true, 10/5min) in effect.
        Services.AddSingleton(new PublicBookingPhoneStandingRateLimiter(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build()));
        Services.AddScoped(_ => new PublicBookingCircuitClientIp());
        Services.AddScoped(_ => ConsentInForce());
        Services.AddScoped<IPlatformConsentStanding>(_ => new FixedConsentStanding(_asksConsentAgain));
        // #6230 — the phone step's existence lookup reads real Identity (FindByNameAsync + the
        // AccountPhoneConflictLookup query), so it runs against an in-memory PlatformDbContext rather than a
        // substitute that would answer whatever it was told. The Telegram ports are the send channel's.
        var identityDb = "booking-page-" + Guid.NewGuid().ToString("N");
        Services.AddDbContext<PlatformDbContext>(o => o.UseInMemoryDatabase(identityDb));
        Services.AddIdentityCore<FlowOSUser>().AddRoles<FlowOSRole>().AddEntityFrameworkStores<PlatformDbContext>();
        Services.AddScoped(_ => Substitute.For<IPlatformTelegramBindingRepository>());
        Services.AddScoped(_ =>
        {
            var sender = Substitute.For<IPlatformTelegramBotSender>();
            sender.IsConfigured.Returns(false);
            return sender;
        });

        Services.AddScoped(_ => _actorBooking);
        Services.AddScoped(_ => new CreateBookingHandler(PassThroughBookingRepository()));
        Services.AddScoped(_ => WaitlistRepository());
        Services.AddScoped(_ => new JoinWaitlistHandler(WaitlistRepository(), PassThroughBookingRepository()));
        Services.AddScoped(_ => new GenerateLiqPayCheckoutHandler(
            Substitute.For<IPaymentRepository>(),
            new OrderProvisioner(Substitute.For<IOrderRepository>()),
            Substitute.For<ILiqPaySignatureService>(),
            Substitute.For<IPaymentProviderCredentialResolver>(),
            AlwaysProEntitlement(),
            NullLogger<GenerateLiqPayCheckoutHandler>.Instance));
        // #5047 — no online connection seeded here, so GenerateOnlineCheckoutHandler's resolver falls
        // through to LiqPay (its own default when nothing is Connected), preserving this fixture's
        // pre-#5047 behaviour exactly. Monobank routing itself is covered by GenerateOnlineCheckoutHandlerTests.
        Services.AddScoped(sp => new GenerateOnlineCheckoutHandler(
            new EmptyPaymentProviderConnectionRepository(),
            sp.GetRequiredService<GenerateLiqPayCheckoutHandler>(),
            new CreateMonobankInvoiceHandler(
                Substitute.For<IPaymentRepository>(), new OrderProvisioner(Substitute.For<IOrderRepository>()),
                Substitute.For<IMonobankApiClient>(), Substitute.For<IPaymentProviderCredentialResolver>(),
                new EmptyPaymentProviderConnectionRepository(), AlwaysProEntitlement())));
        Services.AddScoped(_ => slotInstructor ?? new IsActorSlotInstructorHandler(
            Substitute.For<IScheduleSlotRepository>(), Substitute.For<IStudioInstructorRepository>()));
        Services.AddScoped(_ => new GetPaymentStatusByOrderIdQueryHandler(
            Substitute.For<IPaymentRepository>(), Substitute.For<IOrderRepository>()));
        Services.AddScoped(_ => new GetBookingByIdQueryHandler(bookingLookup ?? Substitute.For<IBookingRepository>()));
        Services.AddScoped(_ => new UsableMembershipLookup(
            new GetUsableMembershipQueryHandler(new GetUsableMembershipsQueryHandler(guestMemberships ?? Substitute.For<IMembershipRepository>())),
            Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>(), FixedSlotFormat.Group));

        // [SupplyParameterFromQuery] reads the address, so a query-carrying start is a navigation.
        if (startUri is not null)
            Services.GetRequiredService<NavigationManager>().NavigateTo(startUri);

        Renderer.SetRendererInfo(interactive ? new RendererInfo("Server", isInteractive: true) : new RendererInfo("Static", isInteractive: false));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<BookingPage>(cps => cps
                .Add(p => p.Slug, "demo-studio")
                .Add(p => p.SlotId, SlotId)));

        return (cut.FindComponent<BookingPage>(), Services.GetRequiredService<NavigationManager>());
    }

    // #5047 — GenerateOnlineCheckoutHandler's own resolver, seeded with nothing so it falls through to
    // its LiqPay default; these tests are about the booking flow around the checkout call, not provider
    // routing (see GenerateOnlineCheckoutHandlerTests for that).
    private sealed class EmptyPaymentProviderConnectionRepository : IPaymentProviderConnectionRepository
    {
        public Task<PaymentProviderConnection?> FindAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken ct)
            => Task.FromResult<PaymentProviderConnection?>(null);
        public Task<IReadOnlyList<PaymentProviderConnection>> GetByOwnerAsync(ConnectionOwner owner, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<PaymentProviderConnection>>([]);
        public Task AddAsync(PaymentProviderConnection connection, CancellationToken ct) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FixedLookupScheduleClient(PublicSlotLookup lookup, StudioNapProfile? nap = null) : IPublicScheduleClient
    {
        public Task<FlowOS.Web.Scheduling.CatalogSchedule> GetCatalogScheduleAsync(FlowOS.Web.Scheduling.CatalogScheduleRequest request, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Scheduling.CatalogSchedule(new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>(), new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>()));

        public Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial)> GetPublicCalendarAsync(
            string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<PublicClassSlot>, TrialClassPolicyResult)>(("Demo Studio", [], TrialClassPolicyResult.Disabled));

        public Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<AvailableSlotDto>)>(("Demo Studio", []));

        public Task<PublicSlotLookup> GetSlotDetailAsync(string tenantSlug, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(lookup);

        public Task<StudioNapProfile?> GetStudioNapProfileAsync(string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult(nap);

        public Task<string?> GetStudioFeedSubscribeUrlAsync(
            string tenantSlug, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);

        public Task<IReadOnlyList<PublicPractitionerSessionDto>> GetUpcomingClassesByInstructorAsync(
            Guid instructorActorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PublicPractitionerSessionDto>>([]);
    }

    // #3794 — the reporter's core finding on #3747: hitting a real-but-passed slot must NOT read like
    // hitting a nonexistent one, and neither must send an anonymous visitor to sign in before saying why.
    [Fact]
    public void AnonymousVisitor_AlreadyStartedSlot_SeesReasonInsteadOfSignInRedirect()
    {
        var (cut, nav) = RenderWithLookup(new PublicSlotLookup(null, AlreadyStarted: true), AnonymousUser());

        cut.WaitForAssertion(() => Assert.Contains("bk-error-box", cut.Markup));
        Assert.Contains("This class has already started", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("/account/sign-in", nav.Uri);
    }

    // Control distinguishing the two #3747 examples: a slot that genuinely does not exist keeps the
    // pre-existing generic NotFound copy, never the AlreadyStarted one.
    [Fact]
    public void AnonymousVisitor_NonexistentSlot_SeesGenericNotFoundInsteadOfSignInRedirect()
    {
        var (cut, nav) = RenderWithLookup(new PublicSlotLookup(null, AlreadyStarted: false), AnonymousUser());

        cut.WaitForAssertion(() => Assert.Contains("bk-error-box", cut.Markup));
        Assert.Contains("Class not available", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("This class has already started", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("/account/sign-in", nav.Uri);
    }

    // #8968 (D52-S3) — the sheet stands over a page that has its own h1 (the space's, or the practitioner's): the sheet's title is the heading one level below it,
    // so the page never carries two h1 from 48rem.
    [Fact]
    public void TheSheetTitle_IsAnH2_NotASecondH1()
    {
        var (cut, _) = RenderGuestForm();

        Assert.Equal("H2", cut.Find(".bk-sheet-title").TagName);
        Assert.Empty(cut.FindAll("h1.bk-sheet-title"));
    }

    // #6215 — a genuinely bookable slot no longer requires sign-in at all: #3794's account requirement is
    // gone, replaced by the guest form. #8391 — drawn as the board's one sheet (D19-R2): name and phone together,
    // the account switch ON by default, and no email field (the board has none). Before it (#6230) the form
    // opened on the phone ALONE: name, email and the
    // registration checkbox wait until the page knows whether the number already has an account.
    [Fact]
    public void AnonymousVisitor_BookableSlot_SeesTheClassAndTheWholeBookingSheet()
    {
        var (cut, nav) = RenderGuestForm();

        // The studio's name is the page beneath the sheet now (#7319 3d); the sheet itself names the class.
        Assert.Contains("Hatha Yoga", cut.Find(".bk-sheet-title").TextContent, StringComparison.Ordinal);
        Assert.Contains(PublicPriceDisplay.Format(FullPriceKopecks), cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("/account/sign-in", nav.Uri);

        Assert.Single(cut.FindAll("input[name=phone]"));
        Assert.Single(cut.FindAll("input[name=fullname]"));
        Assert.Empty(cut.FindAll("input[name=email]"));
        Assert.Single(cut.FindAll(".bk-sheet .bk-guest-register button[role=switch][aria-checked=true]"));

        // Sign-in survives as an opt-in escape hatch, not the only path: the quiet line under the fields (D52-S9)
        // opens the sheet of ways, and nothing of it is on the page before.
        Assert.Empty(cut.FindAll(".ws-sheet, .ws-rows"));
        // #7789 (board SpaceBookNote): the note stands between the two fields and the sign-in line.
        var note = cut.Find(".bk-guest-pair").NextElementSibling!;
        Assert.True(note.ClassList.Contains("rnf"));
        Assert.True(note.NextElementSibling!.ClassList.Contains("bk-guest-signin-hint"));

        // K14 B2 (#9875): the name AND the phone name themselves before anything is typed — the label of an empty field stays raised.
        Assert.Equal(2, cut.FindAll(".bk-guest-pair .lf.lf-label-up").Count);
    }

    // #7319 3a-1 (boards PublicLoginWays, SpaceBook) — the line opens the sheet and EVERY row starts its own way at
    // once, coming back to this booking: the passkey picker from here, Telegram's own POST, the external Google
    // challenge, and the e-mail sheet of the sign-in page. A row that opened one page for all four was refused (28.10).
    [Fact]
    public void AccountLine_OpensTheWays_EachRowStartingItsOwnWayBackToThisBooking()
    {
        var (cut, _) = RenderGuestForm();
        var back = $"/s/demo-studio/book/{SlotId}";

        cut.Find(".bk-guest-signin-hint").Click();

        var passkey = cut.Find(".ws-row[data-passkey=sign-in]");
        Assert.Equal(back, passkey.GetAttribute("data-return-url"));

        var telegram = cut.Find("form[action='/account/telegram-signin/start']");
        Assert.Equal("post", telegram.GetAttribute("method"));
        Assert.Equal(back, telegram.QuerySelector("input[name=ReturnUrl]")!.GetAttribute("value"));

        // The whole URL, not a fragment of it: a literal `&amp;` in a Blazor attribute is NOT decoded, so the query
        // read `amp;returnUrl=` and the way back was lost while «method=email» still matched (found live, #7319).
        var email = cut.Find("a.ws-row[href*='method=email']");
        Assert.Equal($"/account/sign-in?method=email&returnUrl={Uri.EscapeDataString(back)}", email.GetAttribute("href"));

        Assert.NotEmpty(cut.FindAll(".ws-lang"));
    }

    // DEC-457 (#14021): outside the EEA, the UK and Switzerland the «Новини простору» switch starts on.
    [Theory]
    [InlineData("UA", "true")]
    [InlineData("DE", "false")]
    public void Guest_FindsTheNewsSwitch_OnOrOff_ByTheCountry(string country, string on)
    {
        UseVisitorCountry(country);

        var (cut, _) = RenderGuestForm();

        Assert.Equal(on, cut.Find(".bk-guest-news button[role=switch]").GetAttribute("aria-checked"));
    }

    // DEC-457 item 3: turned off stays off on the way back from a sign-in.
    [Fact]
    public async Task ANewsSwitchTurnedOff_ComesBackOff_FromTheSignInWays()
    {
        UseVisitorCountry("UA");
        var (cut, _) = RenderGuestForm();

        await cut.Find(".bk-guest-news button[role=switch]").ClickAsync(new());
        cut.Find(".bk-guest-signin-hint").Click();

        var back = $"/s/demo-studio/book/{SlotId}?guestNews=off";
        Assert.Equal($"/account/sign-in?method=email&returnUrl={Uri.EscapeDataString(back)}", cut.Find("a.ws-row[href*='method=email']").GetAttribute("href"));
    }

    // The door is posted what the person did: left on, turned on again, or off.
    [Theory]
    [InlineData(0, "left")]
    [InlineData(1, "")]
    [InlineData(2, "true")]
    public async Task TheRegisterForm_PostsWhatThePersonDidWithTheNewsSwitch(int taps, string posted)
    {
        UseVisitorCountry("UA");
        _trialPolicy = null;
        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.IsBookingOpenAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(), tenantStatus: tenantStatus);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-guest-form")));
        for (var tap = 0; tap < taps; tap++)
            await cut.Find(".bk-guest-news button[role=switch]").ClickAsync(new());

        await SubmitPhoneAsync(cut, "+380671237602", "Ada Lovelace");

        cut.WaitForAssertion(() => Assert.Equal(posted, cut.Find("input[name=MarketingNews]").GetAttribute("value") ?? string.Empty));
    }

    // D52-S5 «нет даних — приховати, не підставляти» (owner 28.10): a host with no Telegram bot has no Telegram row — it would
    // lead to `telegram_unavailable`, a promise without its keeping. The sibling test above is the control: with the bot
    // configured the same sheet draws it, so the absence here is the configuration's doing and not a sheet that drew nothing.
    [Fact]
    public void AccountLine_OpensTheWays_WithoutTheTelegramRow_WhenTheBotIsNotConfigured()
    {
        _botConfigured = false;
        var (cut, _) = RenderGuestForm();

        cut.Find(".bk-guest-signin-hint").Click();

        Assert.NotEmpty(cut.FindAll(".ws-row[data-passkey=sign-in]"));
        Assert.NotEmpty(cut.FindAll("a.ws-row[href*='method=email']"));
        Assert.Empty(cut.FindAll("form[action='/account/telegram-signin/start']"));
    }

    // #6747 — the HTML autofocus attribute is inert on a form drawn after document load, so the page focuses
    // the field itself once the circuit is interactive — and again for each phase the visitor moves to.
    [Fact]
    public async Task GuestForm_FocusesTheActivePhasesField_AfterRender()
    {
        var (cut, _) = RenderGuestForm();

        cut.WaitForAssertion(() => Assert.Single(JSInterop.Invocations["Blazor._internal.domWrapper.focus"]));

        await SubmitPhoneAsync(cut, "+380671237001", "Ada");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("form[action='/public/book/register'] input[name=Code]")));
        cut.WaitForAssertion(() => Assert.Equal(2, JSInterop.Invocations["Blazor._internal.domWrapper.focus"].Count));
    }

    // #8391 — no account holds the number and the sheet already carries the name: the code goes out at once,
    // there is no second step to fill in.
    [Fact]
    public async Task GuestForm_NewNumberWithAName_SendsTheCodeStraightAway()
    {
        var (cut, _) = RenderGuestForm();

        await SubmitPhoneAsync(cut, "+380671237001", "Ada");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("form[action='/public/book/register'] input[name=Code]")));
        await _sms.Received(1).SendAsync(Arg.Is<SmsMessage>(m => m.To == "+380671237001"), Arg.Any<CancellationToken>());
    }

    // #7408 — a priced slot's guest form offers the payment WAY (DEC-240): three options. #12199 — a visitor the first class is offered
    // to has it selected, as every SpaceBook* board draws it: a newcomer who pays without touching the ways gets the first class.
    [Fact]
    public void GuestForm_PricedSlot_OffersTheThreePaymentWays_WithTheFirstClassSelected()
    {
        var (cut, _) = RenderGuestForm();
        var ways = cut.FindAll(".bk-pay-ways button[role=radio]");
        Assert.Equal(3, ways.Count);
        Assert.Equal(["true", "false", "false"], ways.Select(w => w.GetAttribute("aria-checked")));
        Assert.Same(ways[0], ways.Single(w => w.ClassList.Contains("is-selected")));
    }

    // #12199 — the prod case: a discounted first class at a card-only space. Untouched, the sheet sends the first class and names its price.
    [Fact]
    public async Task GuestForm_DiscountedFirstClass_Untouched_SendsTheFirstClass_AtItsPrice()
    {
        var (cut, _) = RenderGuestForm(Policy(TrialPricingMode.Discounted, 30_000), payments: new ConnectedOptionalPayments(timing: PaymentTimingPolicy.Required));
        Assert.Contains(PublicPriceDisplay.Format(30_000), cut.Find(".bk-guest-form .bk-confirm-btn").TextContent, StringComparison.Ordinal);

        await SubmitPhoneAsync(cut, "+380671237104", "Ada");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("form[action='/public/book/register'] input[name=Code]")));
        Assert.Equal(nameof(PaymentChoice.FirstFree),
            cut.Find("form[action='/public/book/register'] input[name=PaymentWay]").GetAttribute("value"));
    }

    // #9365 — «безкоштовно» is a claim about the studio's policy: a studio that offers no first class has no such
    // row, and one whose first class costs 300 ₴ says 300 ₴ there, never «безкоштовно».
    [Fact]
    public void GuestForm_MembershipRow_SaysTheLowestActivePlanPrice()
    {
        _plans =
        [
            new(Guid.NewGuid(), "Pause", 2, false, 30, 50_000, IsActive: false),
            new(Guid.NewGuid(), "Eight", 8, false, 30, 190_000, IsActive: true),
            new(Guid.NewGuid(), "Four", 4, false, 30, 160_000, IsActive: true),
        ];
        var (cut, _) = RenderGuestForm(Policy(TrialPricingMode.Discounted, 30_000));

        var line = cut.Find("[data-testid=membership-from]").TextContent;
        Assert.Contains(PublicPriceDisplay.Format(160_000), line, StringComparison.Ordinal);
        Assert.DoesNotContain(PublicPriceDisplay.Format(50_000), line, StringComparison.Ordinal);
    }

    [Fact]
    public void GuestForm_MembershipRow_NamesItselfValidForThisClass()
    {
        _plans = [new(Guid.NewGuid(), "Four", 4, false, 30, 160_000, IsActive: true)];
        var (cut, _) = RenderGuestForm(Policy(TrialPricingMode.Discounted, 30_000));

        var row = cut.FindAll(".bk-pay-ways button[role=radio]")[2];
        Assert.Contains("valid for this class", row.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void GuestForm_NoPlanCoversThisClass_OffersNoMembershipWay()
    {
        _plans = [new(Guid.NewGuid(), "Free", 1, false, 30, 0, IsActive: true), new(Guid.NewGuid(), "Off", 4, false, 30, 160_000, IsActive: false)];
        var (cut, _) = RenderGuestForm(Policy(TrialPricingMode.Discounted, 30_000));

        Assert.Empty(cut.FindAll("[data-testid=membership-from]"));
        Assert.Equal(2, cut.FindAll(".bk-pay-ways button[role=radio]").Count);
    }

    [Fact]
    public void GuestForm_IndividualSession_PricesFromTheCheapestPlanThatCoversIndividualSessions()
    {
        _plans =
        [
            new(Guid.NewGuid(), "Groups only", 8, false, 30, 100_000, IsActive: true, Scope: PlanScope.Group),
            new(Guid.NewGuid(), "With one-to-one", 8, false, 30, 190_000, IsActive: true, Scope: PlanScope.Group | PlanScope.Individual),
        ];
        var (cut, _) = RenderGuestForm(Policy(TrialPricingMode.Discounted, 30_000), eventType: "Individual");

        var line = cut.Find("[data-testid=membership-from]").TextContent;
        Assert.Contains(PublicPriceDisplay.Format(190_000), line, StringComparison.Ordinal);
        Assert.DoesNotContain(PublicPriceDisplay.Format(100_000), line, StringComparison.Ordinal);
    }

    [Fact]
    public void GuestForm_IndividualSession_WhenOnlyGroupPlansExist_OffersNoMembershipWay()
    {
        _plans = [new(Guid.NewGuid(), "Groups only", 8, false, 30, 100_000, IsActive: true, Scope: PlanScope.Group)];
        var (cut, _) = RenderGuestForm(Policy(TrialPricingMode.Discounted, 30_000), eventType: "Individual");

        Assert.Empty(cut.FindAll("[data-testid=membership-from]"));
    }

    [Fact]
    public void GuestForm_NoTrialPolicy_ShowsNoFirstClassRow()
    {
        var (cut, _) = RenderGuestForm(noPolicy: true);

        Assert.Equal(2, cut.FindAll(".bk-pay-ways button[role=radio]").Count);
        Assert.Contains("Single", cut.Find(".bk-pay-ways button.is-selected").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void GuestForm_DiscountedPolicy_SaysTheDiscountedAmountOnTheFirstClassRow()
    {
        var (cut, _) = RenderGuestForm(Policy(TrialPricingMode.Discounted, 30_000));

        var rows = cut.FindAll(".bk-pay-ways button[role=radio]");
        Assert.Equal(3, rows.Count);
        Assert.Equal(PublicPriceDisplay.Format(30_000), rows[0].QuerySelector(".bk-pay-way-amount")!.TextContent);
        Assert.DoesNotContain("Booking.Way.FirstFreeAmount", rows[0].TextContent, StringComparison.Ordinal);
    }

    // #9365 (DEC-396, board SpaceBookDiscountCard) — a space that takes only a card says so under the first-class row, before the code.
    [Fact]
    public void GuestForm_CardOnlySpace_DiscountedFirstClass_SaysItIsPaidByCardAfterTheCode()
    {
        var (cut, _) = RenderGuestForm(Policy(TrialPricingMode.Discounted, 30_000), payments: new ConnectedOptionalPayments(timing: PaymentTimingPolicy.Required));

        var firstClass = cut.FindAll(".bk-pay-ways button[role=radio]")[0];
        Assert.Contains("pay by card after the code", firstClass.TextContent, StringComparison.Ordinal);
        Assert.Contains(PublicPriceDisplay.Format(30_000), firstClass.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void GuestForm_SpaceThatAlsoTakesCashOnSite_SaysNothingAboutHowTheFirstClassIsPaid()
    {
        var (cut, _) = RenderGuestForm(Policy(TrialPricingMode.Discounted, 30_000));

        Assert.DoesNotContain("pay by card after the code", cut.Find(".bk-pay-ways").TextContent, StringComparison.Ordinal);
    }

    // #9365 (DEC-396) — the amount the button names is the amount the checkout page asks for, and the booking is the discounted first class.
    [Fact]
    public async Task GuestWithoutAnAccount_CardOnlySpace_AfterTheCode_PaysTheAmountTheButtonNamed()
    {
        var discounted = PublicPriceDisplay.Format(30_000);
        var phone = AccountPhoneKey.TryCreate("+380671237555", out var key) ? key : throw new InvalidOperationException();
        var codes = Substitute.For<IPhoneVerificationCodeRepository>();
        codes.FindLatestAsync(phone, PhoneOtpPurpose.UnauthenticatedBooking, Arg.Any<CancellationToken>())
            .Returns(PhoneVerificationCode.Issue(phone, PhoneOtpPurpose.UnauthenticatedBooking, "123456", TimeProvider.System.GetUtcNow()));
        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.IsBookingOpenAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        var eventDetail = Substitute.For<IEventDetailClient>();
        eventDetail.InitiateGuestBookingPaymentAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.example/invoice"));
        _trialPolicy = Policy(TrialPricingMode.Discounted, 30_000);
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(),
            eventDetail: eventDetail, payments: new ConnectedOptionalPayments(timing: PaymentTimingPolicy.Required),
            tenantStatus: tenantStatus, phoneCodes: codes);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-guest-form")));

        await cut.Find(".flow-switch").ClickAsync(new());
        Assert.Contains(discounted, cut.Find(".bk-guest-form .bk-confirm-btn").TextContent, StringComparison.Ordinal);

        await SubmitPhoneAsync(cut, "+380671237555", "Ada Lovelace");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=code]")));
        cut.Find("input[name=code]").Change("123456");
        await cut.Find(".bk-guest-form .bk-confirm-btn").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.Contains(discounted, cut.Find(".bk-pay-prompt").TextContent, StringComparison.Ordinal));
        Assert.Contains(discounted, cut.Find(".bk-confirm-btn").TextContent, StringComparison.Ordinal);
        Assert.Equal("https://pay.example/invoice", cut.Find("a.bk-confirm-btn").GetAttribute("href"));
        await eventDetail.Received(1).InitiateGuestBookingPaymentAsync(
            "issued-token", Arg.Any<string>(), Arg.Any<string>(),
            Arg.Is<string>(u => u.EndsWith("/b/return/return-key-1", StringComparison.Ordinal) && !u.Contains("issued-token", StringComparison.Ordinal)), Arg.Any<CancellationToken>());
    }

    // #14170 — the account switch off: the page books by itself after the code, and the order of a card-only class is written by an outbox handler.
    // Without the drain the checkout finds no order and the guest is sent to the personal link, past the payment screen.
    [Fact]
    public async Task GuestWithoutAnAccount_CardOnlySpace_TheOutboxIsDrainedBeforeTheCheckoutOpens()
    {
        await using var outboxDb = new OutboxDbContext(new DbContextOptionsBuilder<OutboxDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);
        outboxDb.Messages.Add(OutboxMessage.For(Tenant, "test.marker", "{}", TimeProvider.System.GetUtcNow()));
        await outboxDb.SaveChangesAsync();
        var drained = new SpyOutboxHandler("test.marker");
        Services.AddScoped(_ => new OutboxDrainer(outboxDb, [drained], TimeProvider.System, NullLogger<OutboxDrainer>.Instance));
        var eventDetail = Substitute.For<IEventDetailClient>();
        eventDetail.InitiateGuestBookingPaymentAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => drained.Invoked ? new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.example/invoice") : null);
        _trialPolicy = null;

        var cut = await ConfirmGuestByCodeAsync(new ConnectedOptionalPayments(timing: PaymentTimingPolicy.Required), eventDetail: eventDetail);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("a.bk-confirm-btn[href=\"https://pay.example/invoice\"]")));
    }

    // The page's inline drain returns empty when the background worker has already claimed the booking's event (#10305): the order, and with it the discounted price of a
    // first class, lands a moment later and the checkout is refused until then.
    [Fact]
    public async Task GuestWithoutAnAccount_TheWorkerWritesTheOrderAMomentLater_StillReachesThePaymentScreen()
    {
        var wait = BookingPage.ResumeOrderPollInterval;
        BookingPage.ResumeOrderPollInterval = TimeSpan.FromMilliseconds(1);
        try
        {
            var asked = 0;
            var eventDetail = Substitute.For<IEventDetailClient>();
            eventDetail.InitiateGuestBookingPaymentAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(_ => ++asked < 3 ? null : new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.example/invoice"));
            _trialPolicy = null;

            var cut = await ConfirmGuestByCodeAsync(new ConnectedOptionalPayments(timing: PaymentTimingPolicy.Required), eventDetail: eventDetail);

            cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("a.bk-confirm-btn[href=\"https://pay.example/invoice\"]")));
        }
        finally
        {
            BookingPage.ResumeOrderPollInterval = wait;
        }
    }

    // #14170 — the confirmation asks for money only when money is owed.
    [Fact]
    public async Task GuestConfirmation_OfAPricedClassNothingCovers_AsksForPaymentAtTheSpace()
    {
        _trialPolicy = null;

        var cut = await ConfirmGuestByCodeAsync();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        Assert.NotEmpty(cut.FindAll(".bk-pay-status"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GuestConfirmation_WhenAMembershipCoversTheVisit_AsksForNoPayment(bool cardOnly)
    {
        _trialPolicy = null;

        var cut = await ConfirmGuestByCodeAsync(
            cardOnly ? new ConnectedOptionalPayments(timing: PaymentTimingPolicy.Required) : null, memberships: MembershipOfWhoeverAsks());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        Assert.Empty(cut.FindAll(".bk-pay-status"));
    }

    [Fact]
    public async Task GuestConfirmation_OfAFreeFirstClass_AsksForNoPayment()
    {
        _trialPolicy = Policy(TrialPricingMode.Free);

        var cut = await ConfirmGuestByCodeAsync();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        Assert.Empty(cut.FindAll(".bk-pay-status"));
    }

    // Without a code the typed number is not proven: dropping the line would tell a stranger that somebody's number holds a membership.
    [Fact]
    public async Task ConfirmationWithoutACode_SaysTheSameWhetherOrNotAMembershipCovers()
    {
        _trialPolicy = null;
        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.IsBookingOpenAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(), tenantStatus: tenantStatus, guestMemberships: MembershipOfWhoeverAsks());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-guest-form")));
        await cut.Find(".bk-guest-register button[role=switch]").ClickAsync(new());
        await SubmitPhoneAsync(cut, "+380671237601", "Ada Lovelace");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-nocode button")));

        await cut.Find(".bk-nocode button").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        Assert.NotEmpty(cut.FindAll(".bk-pay-status"));
    }

    private static IMembershipRepository MembershipOfWhoeverAsks()
    {
        var memberships = Substitute.For<IMembershipRepository>();
        memberships.GetByClientAsync(Tenant, Arg.Any<MembershipClientId>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call => [Membership.Create(
                Tenant, call.Arg<MembershipClientId>(), "Monthly", visits: 8, TimeProvider.System.GetUtcNow().AddDays(-1), TimeProvider.System.GetUtcNow().AddMonths(1), scope: PlanScope.Group)]);
        return memberships;
    }

    // The account switch off: the phone, the code, and the page books by itself.
    private async Task<IRenderedComponent<BookingPage>> ConfirmGuestByCodeAsync(
        IPaymentProviderConnectionsClient? payments = null, IEventDetailClient? eventDetail = null, IMembershipRepository? memberships = null)
    {
        var phone = AccountPhoneKey.TryCreate("+380671237555", out var key) ? key : throw new InvalidOperationException();
        var codes = Substitute.For<IPhoneVerificationCodeRepository>();
        codes.FindLatestAsync(phone, PhoneOtpPurpose.UnauthenticatedBooking, Arg.Any<CancellationToken>())
            .Returns(PhoneVerificationCode.Issue(phone, PhoneOtpPurpose.UnauthenticatedBooking, "123456", TimeProvider.System.GetUtcNow()));
        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.IsBookingOpenAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(),
            eventDetail: eventDetail, payments: payments, tenantStatus: tenantStatus, phoneCodes: codes, guestMemberships: memberships);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-guest-form")));
        await cut.Find(".bk-guest-register button[role=switch]").ClickAsync(new());
        await SubmitPhoneAsync(cut, "+380671237555", "Ada Lovelace");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=code]")));
        cut.Find("input[name=code]").Change("123456");
        await cut.Find(".bk-guest-form .bk-confirm-btn").ClickAsync(new());
        return cut;
    }

    private sealed class SpyOutboxHandler(string eventType) : IOutboxEventHandler
    {
        public bool Invoked { get; private set; }

        public string EventType { get; } = eventType;

        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            Invoked = true;
            return Task.CompletedTask;
        }
    }

    // Prod 2026-11-25 — on a space with an accent colour the pay step («Місце заброньовано. Сплатіть …») painted the accent over the whole page: its key carried the accent
    // fill, an absolutely positioned SVG, and only `.bk-sheet .bk-confirm-btn--accent` is `position: relative`, while this step is a `.bk-shell` state. The pay step keeps
    // the tinted pill; no accent fill is drawn outside the sheet.
    [Fact]
    public async Task OnASpaceWithAnAccent_ThePayStepDrawsNoAccentFillOutsideTheSheet()
    {
        var phone = AccountPhoneKey.TryCreate("+380671237555", out var key) ? key : throw new InvalidOperationException();
        var codes = Substitute.For<IPhoneVerificationCodeRepository>();
        codes.FindLatestAsync(phone, PhoneOtpPurpose.UnauthenticatedBooking, Arg.Any<CancellationToken>())
            .Returns(PhoneVerificationCode.Issue(phone, PhoneOtpPurpose.UnauthenticatedBooking, "123456", TimeProvider.System.GetUtcNow()));
        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.IsBookingOpenAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        var eventDetail = Substitute.For<IEventDetailClient>();
        eventDetail.InitiateGuestBookingPaymentAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.example/invoice"));
        _trialPolicy = Policy(TrialPricingMode.Discounted, 30_000);
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var detail = BookableDetail() with { AccentHex = "#58733a", AccentInkHex = "#f8f3ea" };
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(detail, AlreadyStarted: false), AnonymousUser(),
            eventDetail: eventDetail, payments: new ConnectedOptionalPayments(timing: PaymentTimingPolicy.Required),
            tenantStatus: tenantStatus, phoneCodes: codes);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-guest-form")));
        await cut.Find(".flow-switch").ClickAsync(new());
        await SubmitPhoneAsync(cut, "+380671237555", "Ada Lovelace");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=code]")));
        cut.Find("input[name=code]").Change("123456");
        await cut.Find(".bk-guest-form .bk-confirm-btn").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-pay-prompt")));
        var payKey = cut.Find("a.bk-confirm-btn");
        Assert.Empty(payKey.QuerySelectorAll("svg"));
        Assert.DoesNotContain("bk-confirm-btn--accent", payKey.ClassName);
        Assert.Empty(cut.FindAll(".bk-shell svg.akf"));
    }

    // #7408 — «Абонемент» needs an account to hold it, so the way choice shows only while the registration
    // switch is on; the CRM-only no-account path keeps its minimal auto-resolve and offers no radio.
    [Fact]
    public async Task GuestForm_WithoutTheRegistrationSwitch_ShowsNoWayChoice()
    {
        var (cut, _) = RenderGuestForm();
        Assert.NotEmpty(cut.FindAll(".bk-pay-ways"));

        await cut.Find(".bk-guest-register button[role=switch]").ClickAsync(new());

        Assert.Empty(cut.FindAll(".bk-pay-ways"));
    }

    // #7408 — the picked way rides to the register door as a hidden field, and the public sheet carries the
    // consent line (DEC-281) under the booking action.
    [Fact]
    public async Task GuestForm_ChosenWay_RidesToTheDoorAsAHiddenField_WithTheConsentLine()
    {
        var (cut, _) = RenderGuestForm();
        await cut.FindAll(".bk-pay-ways button[role=radio]")[1].ClickAsync(new()); // «Разово», picked away from the first class
        await SubmitPhoneAsync(cut, "+380671237103", "Ada");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("form[action='/public/book/register'] input[name=Code]")));
        Assert.Equal(nameof(PaymentChoice.Single),
            cut.Find("form[action='/public/book/register'] input[name=PaymentWay]").GetAttribute("value"));
        Assert.Single(cut.FindAll("form[action='/public/book/register'] .bk-consent-line"));
    }

    // #6230 — the number already keys an account: a SIGN-IN. The code goes out straight from the phone
    // step, the code step posts to the register door (a sign-in needs a cookie), and neither the name
    // fields nor the "create an account" checkbox is ever shown to someone who has one.
    [Fact]
    public async Task GuestForm_NumberWithAnAccount_SendsASignInCodeStraightAway()
    {
        var (cut, _) = RenderGuestForm();
        await SeedAsync(FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671237002")));

        await SubmitPhoneAsync(cut, "+380671237002");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("form[action='/public/book/register'] input[name=Code]")));
        Assert.Contains("This number has an account", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("input[name=fullname]"));
        Assert.Empty(cut.FindAll(".bk-guest-register"));
        await _sms.Received(1).SendAsync(Arg.Is<SmsMessage>(m => m.To == "+380671237002"), Arg.Any<CancellationToken>());
    }

    // DEC-365 (#7378) — a pre-#5135 account holds the number under an email key. It is NO LONGER refused at the phone step (flowos-ops#2085 did that, and it
    // told anyone who typed a number, before any code, that an email account held it — which the main door never did): it behaves like a keyed number, so the
    // sign-in code goes out and the code step opens. The branch — the claim letter, or a refusal — is the register door's, AFTER the code.
    [Fact]
    public async Task GuestForm_NumberHeldByAnEmailKeyedAccount_SendsTheSameSignInCode_AsAKeyedNumber()
    {
        var (cut, _) = RenderGuestForm();
        var legacy = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380509990001"), "legacy@example.com");
        legacy.UserName = "legacy@example.com";
        legacy.PhoneNumber = "+380671237003";
        await SeedAsync(legacy);

        await SubmitPhoneAsync(cut, "+380671237003");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("form[action='/public/book/register'] input[name=Code]")));
        Assert.Contains("This number has an account", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("signs in with email", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".bk-error-box"));
        Assert.Empty(cut.FindAll("input[name=fullname]"));
        await _sms.Received(1).SendAsync(Arg.Is<SmsMessage>(m => m.To == "+380671237003"), Arg.Any<CancellationToken>());
    }

    // DEC-365 — the page says the same thing for a keyed number and for a number held by an email account: nothing before the code tells them apart.
    [Fact]
    public async Task GuestForm_KeyedAndEmailHeldNumbers_ShowTheSamePhoneStepAnswer()
    {
        var (cut, _) = RenderGuestForm();
        await SeedAsync(FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671237020")));
        var legacy = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380509990002"), "legacy2@example.com");
        legacy.UserName = "legacy2@example.com";
        legacy.PhoneNumber = "+380671237021";
        await SeedAsync(legacy);

        await SubmitPhoneAsync(cut, "+380671237020");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("form[action='/public/book/register'] input[name=Code]")));
        var keyed = WithoutResendCountdown(cut.Find(".bk-guest-form").TextContent.Replace("+380671237020", "N"));

        await cut.Find(".bk-guest-form button.bk-back-link").ClickAsync(new());
        await SubmitPhoneAsync(cut, "+380671237021");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("form[action='/public/book/register'] input[name=Code]")));
        var held = WithoutResendCountdown(cut.Find(".bk-guest-form").TextContent.Replace("+380671237021", "N"));

        Assert.Equal(keyed, held);
    }

    // The code step draws a live resend countdown («1:00», then «0:59»): two captures taken a moment apart can straddle a second and differ in nothing the test is about (it failed once on CI: «in 1:00» against «in 0:59»).
    private static string WithoutResendCountdown(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"\b\d+:\d{2}\b", "T");

    // #6230 review — a name typed for a number that turned out NEW, then backed out of, must not ride along on a
    // sign-in's form: the door's refusal redirect carries it back, and a non-empty name there restores the
    // page as a REGISTRATION, with the wrong copy.
    [Fact]
    public async Task GuestForm_SignInAfterBackingOutOfANewNumber_PostsNoName()
    {
        var (cut, _) = RenderGuestForm();
        await SeedAsync(FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671237006")));
        await SubmitPhoneAsync(cut, "+380671237007", "Ada Lovelace");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("form[action='/public/book/register'] input[name=Code]")));
        await cut.Find(".bk-guest-form button.bk-back-link").ClickAsync(new());

        await SubmitPhoneAsync(cut, "+380671237006");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("form[action='/public/book/register'] input[name=Code]")));
        Assert.Equal(string.Empty, cut.Find("form[action='/public/book/register'] input[name=FullName]").GetAttribute("value") ?? string.Empty);
    }

    // #6215/#6901 — a single word is a complete name: the field says "Name", so it must reach the code step.
    [Fact]
    public async Task GuestForm_SingleWordName_SendsTheCode()
    {
        var (cut, _) = RenderGuestForm();
        await SubmitPhoneAsync(cut, "+380671237004", "Ada");

        await _sms.Received(1).SendAsync(Arg.Is<SmsMessage>(m => m.To == "+380671237004"), Arg.Any<CancellationToken>());
        Assert.DoesNotContain("Enter your name", cut.Markup, StringComparison.Ordinal);
    }

    // A blank name must still block "Send code" — nothing to create a Client from.
    [Fact]
    public async Task GuestForm_BlankName_RefusesBeforeSendingTheCode()
    {
        var (cut, _) = RenderGuestForm();
        await SubmitPhoneAsync(cut, "+380671237005");

        cut.WaitForAssertion(() => Assert.Contains("Enter your name", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("input[name=Code], input[name=code]"));
        await _sms.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    // An unparsable phone never reaches the existence lookup, let alone a send.
    [Fact]
    public async Task GuestForm_InvalidPhone_RefusesAtThePhoneStep()
    {
        var (cut, _) = RenderGuestForm();

        await SubmitPhoneAsync(cut, "not-a-phone");

        cut.WaitForAssertion(() => Assert.Contains("That does not look like a phone number", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("input[name=Code], input[name=code]"));
    }

    // #6230 — the door refused a held number (it re-asks, and spent no code): the fresh circuit its redirect
    // lands on must rebuild the PHONE step with the refusal, not a code step with nothing to type into.
    [Fact]
    public void DoorRefusal_ForAHeldNumber_RestoresThePhoneStep()
    {
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(),
            $"/s/demo-studio/book/{SlotId}?guestPhone=%2B380671237005&guestName=&guestError=phone_held_by_another_sign_in");

        cut.WaitForAssertion(() => Assert.Contains("signs in with email", cut.Markup, StringComparison.Ordinal));
        Assert.Single(cut.FindAll("input[name=phone]"));
        Assert.Empty(cut.FindAll("input[name=Code]"));
    }

    // DEC-282 item 3 (D28-C1; board SpaceBookCode) — a wrong code spent one try, not the code: the door's redirect lands back on the CODE step, saying how many tries are left.
    [Theory]
    [InlineData(2, "Code doesn't match · 2 attempts left")]
    [InlineData(1, "Code doesn't match · 1 attempt left")]
    public void DoorWrongCode_RestoresTheCodeStep_WithTheTriesThatAreLeft(int left, string line)
    {
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(),
            $"/s/demo-studio/book/{SlotId}?guestPhone=%2B380671237005&guestName=&guestError=auth.phone_otp_incorrect&guestAttemptsLeft={left}");

        cut.WaitForAssertion(() => Assert.Contains(line, cut.Find(".bk-error-box").TextContent, StringComparison.Ordinal));
        Assert.Single(cut.FindAll("input[name=Code]"));
        Assert.False(cut.Find("button[type=submit]").HasAttribute("disabled"));
        Assert.Single(cut.FindAll(".pcr-btn"));
    }

    // D28-C1 — the third wrong code locks it: nothing to confirm until a new one is asked for.
    [Fact]
    public void DoorWrongCode_WithNoTriesLeft_LocksTheConfirm_AndLeavesTheResendToAskForANewCode()
    {
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(),
            $"/s/demo-studio/book/{SlotId}?guestPhone=%2B380671237005&guestName=&guestError=auth.phone_otp_incorrect&guestAttemptsLeft=0");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name=Code]")));
        Assert.Contains("Too many attempts", cut.Find(".bk-error-box").TextContent, StringComparison.Ordinal);
        Assert.True(cut.Find("button[type=submit]").HasAttribute("disabled"));
        Assert.False(cut.Find(".pcr-btn").HasAttribute("disabled"));
    }

    // A query value is anybody's: a count the server could not have said is not shown as «ще 99 спроб».
    [Fact]
    public void DoorWrongCode_WithACountTheServerCouldNotHaveSaid_FallsBackToThePlainLine()
    {
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(),
            $"/s/demo-studio/book/{SlotId}?guestPhone=%2B380671237005&guestName=&guestError=auth.phone_otp_incorrect&guestAttemptsLeft=99");

        cut.WaitForAssertion(() => Assert.Contains("That code is incorrect.", cut.Find(".bk-error-box").TextContent, StringComparison.Ordinal));
        Assert.DoesNotContain("attempts left", cut.Find(".bk-error-box").TextContent, StringComparison.Ordinal);
    }

    // DEC-365 (#7378) — the register door proved the code and sent the claim letter: the fresh circuit its redirect lands on says so, once, with the MASKED
    // address, as a status and not an error, and rebuilds the phone step (the code is spent).
    [Fact]
    public void DoorClaimSent_SaysALetterWentToTheMaskedAddress_AsAStatus()
    {
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(),
            $"/s/demo-studio/book/{SlotId}?guestPhone=%2B380671237005&guestName=&guestError=phone_claim_sent&guestClaimTo={Uri.EscapeDataString("m•••@gmail.com")}");

        var box = cut.WaitForElement(".bk-error-box");
        Assert.Equal("status", box.GetAttribute("role"));
        Assert.Contains("bk-error-box--info", box.ClassName, StringComparison.Ordinal);
        Assert.Contains("We sent a letter to m•••@gmail.com", box.TextContent, StringComparison.Ordinal);
        Assert.Single(cut.FindAll("input[name=phone]"));
        Assert.Empty(cut.FindAll("input[name=Code]"));
    }

    // The masked address is a query value, so anybody can write one. A value that is not the exact shape the door writes (first character, three dots, a
    // domain) never reaches the sentence — «we sent a letter to <anything>» would be a phishing line.
    [Theory]
    [InlineData("support@evil.example")]
    [InlineData("m•••@evil.example/pay now")]
    [InlineData("<b>x</b>•••@x.y")]
    [InlineData("")]
    public void DoorClaimSent_WithAnAddressThatIsNotAMask_SaysNoSuchSentence(string claimTo)
    {
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(),
            $"/s/demo-studio/book/{SlotId}?guestPhone=%2B380671237005&guestName=&guestError=phone_claim_sent&guestClaimTo={Uri.EscapeDataString(claimTo)}");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name=phone]")));
        Assert.DoesNotContain("We sent a letter to", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("evil.example", cut.Markup, StringComparison.Ordinal);
    }

    // #6911 — a code that cannot be sent must leave the visitor a way forward: the refusal carries a link
    // to the sign-in door (other ways in) with this booking as the returnUrl.
    [Theory]
    [InlineData("auth.sms_provider_not_configured")]
    [InlineData("auth.phone_otp_send_failed")]
    public void OtpSendRefusal_OffersTheSignInDoorWithThisBookingAsReturnUrl(string refusal)
    {
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(),
            $"/s/demo-studio/book/{SlotId}?guestPhone=%2B380671237005&guestName=&guestError={Uri.EscapeDataString(refusal)}");

        var href = cut.WaitForElement(".bk-error-box a").GetAttribute("href");
        Assert.StartsWith("/account/sign-in?returnUrl=", href, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString($"/s/demo-studio/book/{SlotId}"), href, StringComparison.Ordinal);
    }

    // #7319 3b-1 — the pre-booking page is a sheet now (SpaceBookSignedIn) and no longer carries the class card;
    // the card is still drawn in the states that confirm (here: the seat the visitor already holds), so the people
    // rows and the cover are asserted there.
    private (IRenderedComponent<BookingPage> Cut, NavigationManager Nav) RenderCard(PublicSlotDetail detail, StudioNapProfile? nap = null)
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        return RenderWithLookup(
            new PublicSlotLookup(detail, AlreadyStarted: false), StudentUser(), napProfile: nap,
            eventDetail: new NoResumeEventDetailClient { HeldBookingId = Guid.NewGuid() });
    }

    private static PublicSlotDetail BookableDetail(string eventType = "Class") => new(
        SlotId, "Hatha Yoga", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
        10, 5, "Demo Studio", Tenant, SlotOwner.Studio(Tenant), FullPriceKopecks, Discipline, EventType: eventType);

    // #11751 / DEC-276 — a teacher's class in this studio's hall (ActorRoute): booked as the person's own actor. No studio client, membership or trial.
    private readonly FlowOS.Web.Booking.IVenuelessBookingClient _actorBooking = Substitute.For<FlowOS.Web.Booking.IVenuelessBookingClient>();

    private static PublicSlotDetail RentedHallDetail() => BookableDetail() with
    {
        Owner = SlotOwner.Practitioner(new PlatformActorId(Guid.NewGuid())),
        ActorRoute = true,
    };

    private (IRenderedComponent<BookingPage> Cut, IClientRepository Clients) RenderRentedHall(PublicSlotDetail detail, ClaimsPrincipal user)
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        // The viewer the studio would find if it were asked: linked, and under a Free-mode trial policy.
        var clients = Substitute.For<IClientRepository>();
        clients.FindByLinkedActorAsync(Tenant, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(Client.CreateLinked(Tenant, new PlatformActorId(ActorId), "student@example.com"));
        _trialPolicy = Policy(TrialPricingMode.Free);
        _actorBooking.BookAsync(SlotId, Arg.Any<PlatformActorId>(), BookingAuthor.Person, Arg.Any<AttributionInfo?>(), Arg.Any<CancellationToken>(), null, null, Arg.Any<string?>())
            .Returns(new VenuelessBookingDto(Guid.NewGuid(), ActorId, SlotId, "Confirmed", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.IsBookingOpenAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(detail, AlreadyStarted: false), user, clientRepository: clients, tenantStatus: tenantStatus);
        return (cut, clients);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SignedIn_ClassInARentedHall_IsBookedOnTheActorRoute_WithNoStudioClient(bool confidential)
    {
        var (cut, clients) = RenderRentedHall(RentedHallDetail() with { Confidential = confidential }, StudentUser());
        JSInterop.Setup<FlowOS.Web.Account.AttributionInterop.CapturedAttribution?>("flowosAttribution.get")
            .SetResult(new FlowOS.Web.Account.AttributionInterop.CapturedAttribution("instagram", null, null, null, null, null));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)")));

        await cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)")[^1].ClickAsync(new());   // «На місці»
        cut.Find("textarea[name=studentnote]").Input("Болить коліно");
        await cut.Find(".bk-confirm-btn").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        await _actorBooking.Received(1).BookAsync(
            SlotId, new PlatformActorId(ActorId), BookingAuthor.Person, Arg.Is<AttributionInfo?>(a => a.HasValue && a.Value.UtmSource == "instagram"), Arg.Any<CancellationToken>(), null, null, "Болить коліно");
        Assert.Equal(SlotId, Assert.Single(AdConversions.Booked).SlotId);
        await clients.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await clients.DidNotReceiveWithAnyArgs().FindByLinkedActorAsync(default!, default!, default);
    }

    // #13771 — the question stands on «Booking confirmed» of the public page, for the person who booked.
    [Fact]
    public async Task SignedIn_AfterBooking_TheQuestionIsPut()
    {
        Services.AddSingleton(AfterBookingQuestionTests.AsksAboutTheTeacher());
        var (cut, _) = RenderRentedHall(RentedHallDetail(), StudentUser());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)")));
        Assert.Empty(cut.FindAll("[data-block=after-booking]"));

        await cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)")[^1].ClickAsync(new());
        await cut.Find(".bk-confirm-btn").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box [data-block=after-booking]")));
    }

    // #7558 — the same line on a teacher's own class, and the actor route carries the consent to the booking.
    [Fact]
    public async Task SignedIn_ClassInARentedHall_NewEditionInForce_ShowsTheLine_AndHandsTheConsentToTheActorRoute()
    {
        _asksConsentAgain = true;
        var (cut, _) = RenderRentedHall(RentedHallDetail(), StudentUser());
        _actorBooking.BookAsync(SlotId, Arg.Any<PlatformActorId>(), BookingAuthor.Person, Arg.Any<AttributionInfo?>(), Arg.Any<CancellationToken>(), Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.ConsentRecord?>())
            .Returns(new VenuelessBookingDto(Guid.NewGuid(), ActorId, SlotId, "Confirmed", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)")));
        Assert.Single(cut.FindAll("[data-testid=consent-new-edition]"));

        await cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)")[^1].ClickAsync(new());
        await cut.Find(".bk-confirm-btn").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        await _actorBooking.Received(1).BookAsync(
            SlotId, new PlatformActorId(ActorId), BookingAuthor.Person, Arg.Any<AttributionInfo?>(), Arg.Any<CancellationToken>(),
            Arg.Is<FlowOS.Modules.Booking.Domain.ValueObjects.ConsentRecord?>(c => c != null && c.TermsVersion == 3 && c.PolicyVersion == 2));
    }

    [Fact]
    public void SignedIn_ClassInARentedHall_OffersNoFirstClass_AndNamesTheMembershipAsNotCovering()
    {
        var (cut, _) = RenderRentedHall(RentedHallDetail(), StudentUser());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-pay-way")));
        Assert.Empty(cut.FindAll(".bk-trial-badge"));
        Assert.DoesNotContain(cut.FindAll(".bk-pay-way-name"), e => e.TextContent.Contains("First class", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("doesn’t apply to this class", cut.Find(".bk-pay-way--muted .bk-pay-way-why").TextContent);
    }

    [Fact]
    public void Guest_ClassInARentedHall_IsOfferedTheFullPriceOnly()
    {
        var (cut, _) = RenderRentedHall(RentedHallDetail(), AnonymousUser());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-guest-form .bk-pay-way")));
        Assert.Empty(cut.FindAll("[data-testid=membership-from]"));
        Assert.Contains("350", cut.Find(".bk-confirm-btn").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("booking.class_is_full", ".bk-taken")]
    [InlineData("schedule.slot_not_bookable", ".bk-error-box")]
    [InlineData("booking.slot_not_found", ".bk-error-box")]
    public async Task SignedIn_ClassInARentedHall_SaysWhyTheActorRouteRefused(string code, string surface)
    {
        var (cut, _) = RenderRentedHall(RentedHallDetail(), StudentUser());
        _actorBooking.BookAsync(SlotId, Arg.Any<PlatformActorId>(), BookingAuthor.Person, Arg.Any<AttributionInfo?>(), Arg.Any<CancellationToken>())
            .Returns<VenuelessBookingDto>(_ => throw new InvalidOperationException(code));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)")));

        await cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)")[^1].ClickAsync(new());
        await cut.Find(".bk-confirm-btn").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(surface)));
        Assert.DoesNotContain("Something went wrong", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(cut.FindAll(".bk-success-box"));
    }

    // The guest door books on the actor route and lands here with `?booked=`: asking who owns that booking must not mint the studio a client.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReturnWithAnActorBooking_OnAClassInARentedHall_RecognisesItsOwnerOnly_AndMintsNoStudioClient(bool own)
    {
        var holder = own ? ActorId : Guid.NewGuid();
        var booking = FlowOS.Modules.Booking.Domain.Entities.Booking.CreateForActorOnTenantSlot(
            new PlatformActorId(holder), Tenant, new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(SlotId),
            slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UnixEpoch.AddDays(1), nowUtc: DateTimeOffset.UnixEpoch);
        var bookingLookup = Substitute.For<IBookingRepository>();
        bookingLookup.FindAsync(Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.BookingId>(), Tenant, Arg.Any<CancellationToken>()).Returns(booking);
        var clients = Substitute.For<IClientRepository>();
        var eventDetail = Substitute.For<IEventDetailClient>();
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;

        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(RentedHallDetail() with { PriceKopecks = 0 }, AlreadyStarted: false), StudentUser(),
            startUri: $"/s/demo-studio/book/{SlotId}?booked={booking.Id.Value}",
            eventDetail: eventDetail, clientRepository: clients, bookingLookup: bookingLookup);

        cut.WaitForAssertion(() => Assert.Equal(own, cut.FindAll(".bk-success-box").Count > 0));
        if (!own)
            Assert.NotEmpty(cut.FindAll(".bk-confirm-btn"));
        clients.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    private bool _botConfigured = true;
    private TenantTrialPolicy? _trialPolicy;

    private static TenantTrialPolicy Policy(TrialPricingMode mode, long? discountedKopecks = null) =>
        TenantTrialPolicy.Create(Tenant, true, mode, discountedKopecks, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));

    // The guest sheet's «Перше заняття · безкоштовно» row exists only under an enabled Free-mode policy (#9365),
    // so the tests of that row render under one; a test of another policy says so.
    private (IRenderedComponent<BookingPage> Cut, NavigationManager Nav) RenderGuestForm(TenantTrialPolicy? policy = null, bool noPolicy = false, IPaymentProviderConnectionsClient? payments = null, string eventType = "Class")
    {
        _trialPolicy = noPolicy ? null : policy ?? Policy(TrialPricingMode.Free);
        var (cut, nav) = RenderWithLookup(new PublicSlotLookup(BookableDetail(eventType), AlreadyStarted: false), AnonymousUser(), payments: payments);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-guest-form")));
        return (cut, nav);
    }

    // DEC-282 item 5 (D28-C3, D28-K9; board SpaceBookCode) — «Записатися без облікового запису» on the code step is a booking with NO code: the Client is
    // created flagged unconfirmed and never looked up by the typed number.
    private async Task<(IRenderedComponent<BookingPage> Cut, IClientRepository Clients)> RenderCodeStepAsync(PublicSlotLookup lookup, bool accountSwitchOff, IPaymentProviderConnectionsClient? payments = null)
    {
        var clients = Substitute.For<IClientRepository>();
        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.IsBookingOpenAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var (cut, _) = RenderWithLookup(lookup, AnonymousUser(), clientRepository: clients, tenantStatus: tenantStatus, payments: payments);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-guest-form")));
        if (accountSwitchOff)
            await cut.Find(".bk-guest-register button[role=switch]").ClickAsync(new());
        await SubmitPhoneAsync(cut, "+380671237601", "Ada Lovelace");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=code], input[name=Code]")));
        return (cut, clients);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CodeStep_OfAStudiosClass_OffersBookingWithoutAnAccount_WhicheverWayTheSwitchIsSet(bool accountSwitchOff)
    {
        _trialPolicy = null;
        var (cut, _) = await RenderCodeStepAsync(new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), accountSwitchOff);

        var link = Assert.Single(cut.FindAll(".bk-nocode button"));
        Assert.Equal("Book without an account", link.TextContent);
    }

    // #11912 (board SpaceBookCode) — the line under «Записатися без облікового запису» says what the choice costs, not only that no
    // messages come: the booking is not kept in a FlowOS account, and the personal link is the only way back.
    [Fact]
    public async Task CodeStep_NoCodeNote_SaysTheBookingIsNotKeptInAnAccount_AndTheOnlyWayBack()
    {
        _trialPolicy = null;
        var (cut, _) = await RenderCodeStepAsync(new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), accountSwitchOff: false);

        var note = Assert.Single(cut.FindAll(".bk-nocode .bk-nocode-note")).TextContent;
        Assert.Contains("not kept in a FlowOS account", note, StringComparison.Ordinal);
        Assert.Contains("personal link is the only way back", note, StringComparison.Ordinal);
        Assert.DoesNotContain("sends you no messages", note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CodeStep_OfAPractitionersClass_OffersNoWayWithoutACode()
    {
        _trialPolicy = null;
        var practitioners = BookableDetail() with { Owner = SlotOwner.Practitioner(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid())) };

        var (cut, _) = await RenderCodeStepAsync(new PublicSlotLookup(practitioners, AlreadyStarted: false), accountSwitchOff: false);

        Assert.Empty(cut.FindAll(".bk-nocode"));
    }

    [Fact]
    public async Task BookingWithoutACode_CreatesAFlaggedClientWithoutLookingTheNumberUp_AndConfirmsTheBooking()
    {
        _trialPolicy = null;
        var (cut, clients) = await RenderCodeStepAsync(new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), accountSwitchOff: true);

        await cut.Find(".bk-nocode button").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        await clients.Received(1).AddAsync(
            Arg.Is<Client>(c => c.IsPhoneUnconfirmed && c.Phone == "+380671237601" && c.LinkedActorId == null), Arg.Any<CancellationToken>());
        await clients.DidNotReceiveWithAnyArgs().FindByPhoneAsync(default, default!, default);
        Assert.Equal(SlotId, Assert.Single(AdConversions.Booked).SlotId);
    }

    [Fact]
    public async Task BookingWithoutACode_RecordsThePlatformVersionsInForceAtThatMoment()
    {
        _trialPolicy = null;
        var (cut, _) = await RenderCodeStepAsync(new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), accountSwitchOff: true);

        await cut.Find(".bk-nocode button").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        await _bookingRepository!.Received(1).AddAsync(
            Arg.Is<FlowOS.Modules.Booking.Domain.Entities.Booking>(b => b.Consent != null
                && b.Consent.TermsVersion == 3 && b.Consent.PolicyVersion == 2
                && b.Consent.Channel == FlowOS.Modules.Booking.Domain.ValueObjects.ConsentChannel.PublicPage),
            Arg.Any<CancellationToken>());
    }

    // #7635 (DEC-341) — both doors of the public booking page record that the booking came through it, so the host's roster can say «через /s».
    [Fact]
    public async Task BookingWithoutACode_RecordsThatItCameThroughThePublicPage()
    {
        _trialPolicy = null;
        var (cut, _) = await RenderCodeStepAsync(new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), accountSwitchOff: true);

        await cut.Find(".bk-nocode button").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        await _bookingRepository!.Received(1).AddAsync(
            Arg.Is<FlowOS.Modules.Booking.Domain.Entities.Booking>(b => b.BookedThrough == FlowOS.Modules.Booking.Domain.ValueObjects.BookedThrough.PublicPage),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void SignedIn_Confirm_RecordsThatItCameThroughThePublicPage()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;

        var cut = RenderReady(trialPolicy: null, hasMembership: true);
        // #7789 — the note typed on the sheet is written with the booking.
        var note = cut.Find("textarea[name=studentnote]");
        Assert.Equal("500", note.GetAttribute("maxlength"));
        note.Input("Болить коліно");
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        _bookingRepository!.Received(1).AddAsync(
            Arg.Is<FlowOS.Modules.Booking.Domain.Entities.Booking>(b => b.BookedThrough == FlowOS.Modules.Booking.Domain.ValueObjects.BookedThrough.PublicPage && b.StudentNote == "Болить коліно"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BookingWithACode_StillCreatesAConfirmedClient()
    {
        _trialPolicy = null;
        var phone = AccountPhoneKey.TryCreate("+380671237601", out var key) ? key : throw new InvalidOperationException();
        var codes = Substitute.For<IPhoneVerificationCodeRepository>();
        codes.FindLatestAsync(phone, PhoneOtpPurpose.UnauthenticatedBooking, Arg.Any<CancellationToken>())
            .Returns(PhoneVerificationCode.Issue(phone, PhoneOtpPurpose.UnauthenticatedBooking, "123456", TimeProvider.System.GetUtcNow()));
        var clients = Substitute.For<IClientRepository>();
        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.IsBookingOpenAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(), clientRepository: clients, tenantStatus: tenantStatus, phoneCodes: codes);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-guest-form")));
        cut.Find("textarea[name=studentnote]").Input("Прийду раніше");
        await cut.Find(".bk-guest-register button[role=switch]").ClickAsync(new());
        await SubmitPhoneAsync(cut, "+380671237601", "Ada Lovelace");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=code]")));
        cut.Find("input[name=code]").Change("123456");

        await cut.Find(".bk-guest-form .bk-confirm-btn").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        await clients.Received(1).AddAsync(Arg.Is<Client>(c => !c.IsPhoneUnconfirmed), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void TheWayWithoutACode_IsOfferedOnlyWhereNothingRequiresProof(bool practitioner, bool card, bool expected) =>
        Assert.Equal(expected, FlowOS.Web.Booking.PublicBookingWithoutCode.IsOffered(practitioner, card));

    private static async Task SubmitPhoneAsync(IRenderedComponent<BookingPage> cut, string phone, string? name = null)
    {
        if (name is not null) cut.Find("input[name=fullname]").Change(name);
        cut.Find("input[name=phone]").Change(phone);
        await cut.Find(".bk-guest-form .bk-confirm-btn").ClickAsync(new());
    }

    private async Task SeedAsync(FlowOSUser user)
    {
        using var scope = Services.GetRequiredService<IServiceScopeFactory>().CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<FlowOSUser>>();
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
    }

    // #5446 — the class's own description, full text and unclamped (unlike the classes-listing card):
    // the visitor already committed to this one class, so nothing is truncated.
    [Fact]
    public void Description_RendersInFull_BelowTheStudioName()
    {
        var detail = BookableDetail() with { Description = "A gentle morning practice for all levels." };
        var (cut, _) = RenderCard(detail);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-slot-desc")));
        Assert.Equal("A gentle morning practice for all levels.", cut.Find(".bk-slot-desc").TextContent);
    }

    // DEC-276 / DEC-281 (#7494, boards SpaceBookPractitioner / DeskSpaceBookPractitioner) — on a class a PRACTITIONER owns the account switch is not offered (the consent line stays).
    [Fact]
    public void GuestSheet_OfAPractitionersClass_OffersNoAccountSwitch()
    {
        var practitioners = BookableDetail() with { Owner = SlotOwner.Practitioner(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid())) };

        var (cut, _) = RenderWithLookup(new PublicSlotLookup(practitioners, AlreadyStarted: false), AnonymousUser());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-sheet input[name=phone]")));
        Assert.Empty(cut.FindAll(".bk-guest-register"));
        Assert.Empty(cut.FindAll(".bk-guest-news"));
        Assert.Single(cut.FindAll(".bk-sheet .bk-consent-line"));
    }

    // #11765 (boards SpaceBookPractitioner): the consent line of a teacher's class does not say the space sees the person's name and phone, no space client exists.
    [Fact]
    public void ConsentLine_OnTheActorRoute_DoesNotSayTheSpaceSeesThePerson()
    {
        var practitioners = BookableDetail() with { Owner = SlotOwner.Practitioner(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid())), ActorRoute = true };

        var (cut, _) = RenderWithLookup(new PublicSlotLookup(practitioners, AlreadyStarted: false), AnonymousUser());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-sheet .bk-consent-line")));
        Assert.Contains("FlowOS Terms", cut.Find(".bk-sheet .bk-consent-line").TextContent);
        Assert.DoesNotContain("The space sees", cut.Find(".bk-sheet .bk-consent-line").TextContent);
    }

    // The route, not the owner (review of the PR): a teacher's class in a hall that is NOT on the actor route (the flag off, not confidential) is booked as a studio client, and the space does see the person.
    [Fact]
    public void ConsentLine_OfAPractitionersClassOffTheActorRoute_StillSaysTheSpaceSeesThePerson()
    {
        var practitioners = BookableDetail() with { Owner = SlotOwner.Practitioner(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid())), ActorRoute = false };

        var (cut, _) = RenderWithLookup(new PublicSlotLookup(practitioners, AlreadyStarted: false), AnonymousUser());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-sheet .bk-consent-line")));
        Assert.Contains("The space sees your name and phone", cut.Find(".bk-sheet .bk-consent-line").TextContent);
    }

    // The control: a studio's class keeps the sentence, so the test above cannot pass for a line that never had it.
    [Fact]
    public void ConsentLine_OfAStudiosClass_StillSaysTheSpaceSeesThePerson()
    {
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-sheet .bk-consent-line")));
        Assert.Contains("The space sees your name and phone", cut.Find(".bk-sheet .bk-consent-line").TextContent);
    }

    // The control: a studio's own class still offers it, on by default (D28-B1).
    [Fact]
    public void GuestSheet_OfAStudiosClass_StillOffersTheAccountSwitch_OnByDefault()
    {
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-guest-register button[role=switch][aria-checked=true]")));
    }

    // DEC-281 item 2 (board SpaceBook, row «Новини простору») — its own switch, OFF by default, under the account switch of a studio's class.
    [Fact]
    public void GuestSheet_OfAStudiosClass_OffersTheNewsSwitch_OffByDefault()
    {
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-guest-news button[role=switch][aria-checked=false]")));
        Assert.Contains("Space news", cut.Find(".bk-guest-news").TextContent, StringComparison.Ordinal);
    }

    // #9212 — the booking sheet (SpaceBook / SpaceBookSignedIn) carries the class's description under the time row.
    [Fact]
    public void Description_ShowsInTheGuestSheet_UnderTheTimeRow()
    {
        var detail = BookableDetail() with { Description = "A gentle morning practice for all levels." };
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(detail, AlreadyStarted: false), AnonymousUser());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-sheet .bk-slot-desc")));
        Assert.Equal("A gentle morning practice for all levels.", cut.Find(".bk-sheet .bk-slot-desc").TextContent);
        Assert.Equal("bk-sheet-when", cut.Find(".bk-sheet .bk-slot-desc").PreviousElementSibling!.ClassName);
    }

    [Fact]
    public void Description_ShowsInTheSignedInSheet_UnderTheTimeRow()
    {
        var detail = BookableDetail() with { Description = "A gentle morning practice for all levels." };
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(detail, AlreadyStarted: false), StudentUser());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-sheet .bk-slot-desc")));
        Assert.Equal("bk-sheet-when", cut.Find(".bk-sheet .bk-slot-desc").PreviousElementSibling!.ClassName);
    }

    // #7439, D52-P4 (board SpaceBook): the studio's accent fills the main key of the sheet; a studio with none keeps the key it has.
    [Fact]
    public void Sheet_WithAnAccent_FillsTheMainKeyWithIt()
    {
        var detail = BookableDetail() with { AccentHex = "#8a4f7d", AccentInkHex = "#f8f3ea" };
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(detail, AlreadyStarted: false), StudentUser());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-sheet .bk-confirm-btn")));
        var key = cut.Find(".bk-sheet .bk-confirm-btn");
        Assert.Contains("bk-confirm-btn--accent", key.ClassName);
        Assert.Equal("#8a4f7d", key.QuerySelector("svg rect")!.GetAttribute("fill"));
        Assert.NotEmpty(key.QuerySelectorAll(".bk-confirm-text"));
    }

    [Fact]
    public void Sheet_WithADarkInkAccent_UsesTheDarkInk()
    {
        var detail = BookableDetail() with { AccentHex = "#f2c14e", AccentInkHex = "#181712" };
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(detail, AlreadyStarted: false), StudentUser());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-sheet .bk-confirm-btn")));
        Assert.Contains("bk-confirm-btn--dark-ink", cut.Find(".bk-sheet .bk-confirm-btn").ClassName);
    }

    [Fact]
    public void Sheet_WithNoAccent_KeepsTheKeyItHas()
    {
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), StudentUser());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-sheet .bk-confirm-btn")));
        var key = cut.Find(".bk-sheet .bk-confirm-btn");
        Assert.DoesNotContain("bk-confirm-btn--accent", key.ClassName);
        Assert.Empty(key.QuerySelectorAll("svg"));
    }

    [Fact]
    public void NoDescription_RendersNoBlock()
    {
        var detail = new PublicSlotDetail(
            SlotId, "Hatha Yoga", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, 5, "Demo Studio", Tenant, SlotOwner.Studio(Tenant), FullPriceKopecks, Discipline);
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(detail, AlreadyStarted: false), StudentUser());

        cut.WaitForAssertion(() => Assert.Contains("Hatha Yoga", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".bk-slot-desc"));
    }

    // DEC-331 (K2, #7607): the booking carries no GTM event marker — not begin_booking, not complete_booking. The funnel is counted by the server.
    [Fact]
    public void SignInRequired_CarriesNoGtmEventMarker()
    {
        var detail = new PublicSlotDetail(
            SlotId, "Hatha Yoga", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, 5, "Demo Studio", Tenant, SlotOwner.Studio(Tenant), FullPriceKopecks, Discipline);
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(detail, AlreadyStarted: false), AnonymousUser());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-sheet-page")));
        Assert.Empty(cut.FindAll("[data-track-event]"));
    }

    // #5450 — who teaches. The name is a LINK exactly when the teacher has an Active public profile
    // (PublicSlotDetail.InstructorProfileSlug is non-null only then, resolved in GetSlotDetailAsync), so
    // the page never renders a dead link — the same rule #3728 and #4801 hold to.
    [Fact]
    public void InstructorWithActiveProfile_RendersTheNameAsALinkToThatProfile()
    {
        var detail = new PublicSlotDetail(
            SlotId, "Hatha Yoga", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, 5, "Demo Studio", Tenant, SlotOwner.Studio(Tenant), FullPriceKopecks, Discipline,
            InstructorName: "Ada Lovelace", InstructorProfileSlug: "ada-lovelace");
        var (cut, _) = RenderCard(detail);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-slot-teacher")));
        var link = cut.Find(".bk-slot-teacher a");
        Assert.Equal("/p/ada-lovelace", link.GetAttribute("href"));
        Assert.Equal("Ada Lovelace", link.TextContent);
    }

    // An instructor with no linked actor, or one whose practitioner profile is not Active, resolves no
    // slug — the name is still stated, as plain text. Naming the teacher is the point; linking is the
    // bonus that has to lead somewhere.
    [Fact]
    public void InstructorWithoutAProfile_RendersTheNameAsPlainTextNotALink()
    {
        var detail = new PublicSlotDetail(
            SlotId, "Hatha Yoga", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, 5, "Demo Studio", Tenant, SlotOwner.Studio(Tenant), FullPriceKopecks, Discipline,
            InstructorName: "Ada Lovelace");
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(detail, AlreadyStarted: false), StudentUser());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-slot-teacher")));
        Assert.Equal("Ada Lovelace", cut.Find(".bk-slot-teacher").TextContent.Trim());
        Assert.Empty(cut.FindAll(".bk-slot-teacher a"));
    }

    // A slot with no instructor, or one whose roster entry has been removed, renders NO line — not an
    // empty block and not a placeholder (AvailableSlotDto.InstructorName's rule, #3635).
    [Fact]
    public void SlotWithNoInstructor_RendersNoTeacherLineAtAll()
    {
        var detail = new PublicSlotDetail(
            SlotId, "Hatha Yoga", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, 5, "Demo Studio", Tenant, SlotOwner.Studio(Tenant), FullPriceKopecks, Discipline);
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(detail, AlreadyStarted: false), StudentUser());

        cut.WaitForAssertion(() => Assert.Contains("Hatha Yoga", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".bk-slot-teacher"));
    }

    // #6746 — the card's header is EventDetail's people pair: a teacher row with the person's face and a studio
    // row with the studio's squircle mark, each one 44px slot. Both ride the public slot read.
    [Fact]
    public void PeopleRows_DrawTheTeacherFaceAndTheStudioLogo()
    {
        var detail = new PublicSlotDetail(
            SlotId, "Hatha Yoga", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, 5, "Demo Studio", Tenant, SlotOwner.Studio(Tenant), FullPriceKopecks, Discipline,
            InstructorName: "Ada Lovelace", InstructorAvatarUrl: "/media/ada-face", StudioLogoUrl: "/media/studio-mark");
        var (cut, _) = RenderCard(detail);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".bk-person").Count));
        Assert.Contains("/media/ada-face", cut.Find(".bk-person:not(.bk-person--sub)").InnerHtml, StringComparison.Ordinal);
        Assert.Equal("/media/studio-mark", cut.Find(".bk-person--sub .bk-face-img").GetAttribute("src"));
        Assert.Empty(cut.FindAll(".bk-face-initial"));
    }

    // No photo and no logo is the ordinary case for a young studio: both rows still render, each falling back
    // to the initial — a complete rendering, never a placeholder picture or a missing row.
    [Fact]
    public void PeopleRows_FallBackToTheInitial_WhenThereIsNoPhotoOrLogo()
    {
        var detail = new PublicSlotDetail(
            SlotId, "Hatha Yoga", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, 5, "Demo Studio", Tenant, SlotOwner.Studio(Tenant), FullPriceKopecks, Discipline,
            InstructorName: "Ada Lovelace");
        var (cut, _) = RenderCard(detail);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".bk-person").Count));
        Assert.Equal("D", cut.Find(".bk-person--sub .bk-face-initial").TextContent.Trim());
        Assert.Empty(cut.FindAll(".bk-face-img"));
        Assert.Contains("A", cut.Find(".bk-person:not(.bk-person--sub)").TextContent, StringComparison.Ordinal);
    }

    // #5445 — the cover reached only this page's og:image, so a link shared into a messenger rendered a
    // photograph the page it opened did not contain. Asserted on the anonymous state because that is the
    // first thing a visitor arriving from a shared link actually sees.
    [Fact]
    public void SlotWithCover_RendersTheCoverBandOnTheSlotCard()
    {
        var detail = new PublicSlotDetail(
            SlotId, "Hatha Yoga", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, 5, "Demo Studio", Tenant, SlotOwner.Studio(Tenant), FullPriceKopecks, Discipline, "/media/cover-1");
        var (cut, _) = RenderCard(detail);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-slot-cover")));
        var img = cut.Find(".bk-slot-cover img");
        Assert.Equal("/media/cover-1", img.GetAttribute("src"));
        Assert.Equal("lazy", img.GetAttribute("loading"));
        // Decorative — the class's title sits directly under the band (canon → the classes spec § Cover image).
        Assert.Equal("", img.GetAttribute("alt"));
    }

    // No cover renders no band: no placeholder tile and no reserved height, deliberately unlike
    // EventDetail's hero, which keeps one because it is a landmark above the fold rather than a face.
    [Fact]
    public void SlotWithoutCover_RendersNoBandAndNoPlaceholder()
    {
        var detail = new PublicSlotDetail(
            SlotId, "Hatha Yoga", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, 5, "Demo Studio", Tenant, SlotOwner.Studio(Tenant), FullPriceKopecks, Discipline);
        var (cut, _) = RenderCard(detail);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-slot-card")));
        Assert.Empty(cut.FindAll(".bk-slot-cover"));
        Assert.Empty(cut.FindAll(".bk-slot-card img"));
    }

    // Discovery-graph edge (page-canon §6, StorefrontDiscoveryGraphCoverageTests → EdgesOwed["BookingPage.razor"],
    // #3794): a visitor who lands here — from any state, not just a successful booking — must have a way
    // back to the studio's schedule. Checked in the AlreadyStarted refusal specifically, since that is the
    // new state this issue adds: a visitor told "this class already happened" is exactly who needs it most.
    [Fact]
    public void AlreadyStartedRefusal_LinksBackToTheStudiosClassList()
    {
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(null, AlreadyStarted: true), AnonymousUser());

        cut.WaitForAssertion(() => Assert.Contains("bk-error-box", cut.Markup));
        var backLink = cut.Find(".bk-back-link");
        Assert.Equal("/s/demo-studio/classes", backLink.GetAttribute("href"));
    }

    // #5570, found in review — the two surfaces are told DIFFERENT things, so "was this explained?" has
    // two answers. A held seat falls through to «сплатіть у студії», which explains the situation; the
    // error box falls through to «щось пішло не так», which explains nothing. This case is the one that
    // separates them: `payment.provider_not_connected` HAS a message in the error-box switch and none in
    // the pay-refusal one, so measuring it against the wrong switch reports a code as explained while the
    // person was handed the catch-all — and sends whoever is on call looking for copy that is already
    // there, or past copy that is missing.
    [Fact]
    public void RefusalOnAHeldSeat_MeasuresUnexplainedAgainstThePayRefusalCopy()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var log = new CapturingLoggerProvider();
        Services.AddSingleton<ILoggerProvider>(log);

        var resolver = Substitute.For<IPaymentProviderCredentialResolver>();
        resolver.ResolveAsync(Arg.Any<ConnectionOwner>(), Arg.Any<PaymentProvider>(), Arg.Any<CancellationToken>())
            .Returns<Task<ResolvedProviderCredential>>(_ => throw new InvalidOperationException("payment.provider_not_connected"));

        var cut = RenderReady(trialPolicy: null, credentialResolver: resolver);
        cut.Find(".bk-pay-way:not(.bk-pay-way--muted)").Click();
        cut.Find(".bk-confirm-btn").Click();

        // The seat is held and the refusal is about the money — the student is told they are booked.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        var record = Assert.Single(log.Records, r => r.Message.Contains("Booking refused", StringComparison.Ordinal));
        Assert.Contains("shown HeldSeat", record.Message, StringComparison.Ordinal);
        Assert.Contains("unexplained=True", record.Message, StringComparison.Ordinal);
    }

    // #5570 — a refusal the student is SHOWN must leave a record. Both of these were silent before:
    // ConfirmAsync assigned the code to a field and dropped the exception, so a production report of
    // «щось пішло не так» could not be traced to a code by anyone, at any log level.
    //
    // Seen failing first, both of them, against the pre-fix page: zero log records either way.
    [Fact]
    public void RefusalBeforeTheBooking_IsLoggedWithItsCodeAndTheSlot()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var log = new CapturingLoggerProvider();
        Services.AddSingleton<ILoggerProvider>(log);

        var cut = RenderReady(trialPolicy: null, tenantStatusThrows: new InvalidOperationException("tenant.suspended"));
        cut.Find(".bk-pay-way:not(.bk-pay-way--muted)").Click();
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-error-box")));
        var record = Assert.Single(log.Records, r => r.Message.Contains("Booking refused", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Contains("tenant.suspended", record.Message, StringComparison.Ordinal);
        Assert.Contains(SlotId.ToString(), record.Message, StringComparison.Ordinal);
        // The code HAS its own copy, so nothing is owed to the student here — the flag exists to separate
        // this case from the one below, which is the one that needs a message written.
        Assert.Contains("shown ErrorBox", record.Message, StringComparison.Ordinal);
        Assert.Contains("unexplained=False", record.Message, StringComparison.Ordinal);
    }

    // The case the production report was: a code with no mapping, so the student is told «щось пішло не
    // так» and the page cannot say more. The log line is then the ONLY thing that can name it, which is
    // why it also carries that the copy is missing rather than leaving that to be noticed by a human.
    [Fact]
    public void UnmappedRefusal_IsLoggedAsUnexplained()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var log = new CapturingLoggerProvider();
        Services.AddSingleton<ILoggerProvider>(log);

        var cut = RenderReady(trialPolicy: null, tenantStatusThrows: new InvalidOperationException("some.code_with_no_copy"));
        cut.Find(".bk-pay-way:not(.bk-pay-way--muted)").Click();
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-error-box")));
        var record = Assert.Single(log.Records, r => r.Message.Contains("Booking refused", StringComparison.Ordinal));
        Assert.Contains("some.code_with_no_copy", record.Message, StringComparison.Ordinal);
        Assert.Contains("unexplained=True", record.Message, StringComparison.Ordinal);
    }

    // #6987 — the four refusal keys thrown directly on the visitor create/submit path (Booking.cs) were
    // unmapped in ErrorMessageFor, so a real visitor got «щось пішло не так» and the refusal logged
    // unexplained=True, tripping FlowOSProdBookingRefusalUnexplained in prod. Each now has copy, so the
    // same path logs unexplained=False. The red control for this is its sibling
    // UnmappedRefusal_IsLoggedAsUnexplained above: it drives the identical path with a still-unmapped key
    // and asserts unexplained=True — i.e. these four would read True before the ErrorMessageFor mapping.
    [Theory]
    [InlineData("booking.slot_not_open_for_booking")]
    [InlineData("booking.class_already_started")]
    // #7012 — the fifth sibling: the tenant launch gate, reachable at submit since this issue.
    [InlineData("tenant.booking_not_open")]
    // #2452 — the sixth: a duplicate payment order id (prod, 2026-10-16: payment.order_id_exists).
    [InlineData("payment.order_id_exists")]
    // #11379 — the seventh: the booker's contact matches a studio client linked to another account.
    [InlineData("crm.client_already_linked_to_different_actor")]
    public void VisitorReachableRefusal_IsExplained_NotUnexplained(string key)
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var log = new CapturingLoggerProvider();
        Services.AddSingleton<ILoggerProvider>(log);

        var cut = RenderReady(trialPolicy: null, tenantStatusThrows: new InvalidOperationException(key));
        cut.Find(".bk-pay-way:not(.bk-pay-way--muted)").Click();
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-error-box")));
        var record = Assert.Single(log.Records, r => r.Message.Contains("Booking refused", StringComparison.Ordinal));
        Assert.Contains(key, record.Message, StringComparison.Ordinal);
        Assert.Contains("unexplained=False", record.Message, StringComparison.Ordinal);
        // nit (QA, #6989) — IStringLocalizer returns the resource KEY on a missing .resx value, which is
        // ≠ the generic string, so "unexplained=False" alone would stay green with a raw "Booking.Error.*"
        // key on screen. Assert the shown copy actually resolved to human text, not the key name.
        Assert.DoesNotContain("Booking.Error.", cut.Find(".bk-error-box").TextContent, StringComparison.Ordinal);
    }

    // #7012 — the ENFORCEMENT half, end to end: a tenant whose launch gate is closed (IsBookingOpenAsync
    // false) makes ConfirmAsync pass TenantBookingClosed:true, the real Booking.Create (run through
    // PassThroughBookingRepository) throws tenant.booking_not_open, and the page shows the specific copy and
    // logs the refusal as explained. The sibling theory above drives the mapping from a simulated throw;
    // this one proves the wiring that makes the key reachable — the server-side load gate blocks a gate
    // closed at page-load, so the race this closes is a host re-closing booking mid-checkout.
    [Fact]
    public void ClosedTenantLaunchGate_RefusesWithSpecificCopy_NotUnexplained()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var log = new CapturingLoggerProvider();
        Services.AddSingleton<ILoggerProvider>(log);

        var cut = RenderReady(trialPolicy: null, bookingOpen: false);
        cut.Find(".bk-pay-way:not(.bk-pay-way--muted)").Click();
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-error-box")));
        var record = Assert.Single(log.Records, r => r.Message.Contains("Booking refused", StringComparison.Ordinal));
        Assert.Contains("tenant.booking_not_open", record.Message, StringComparison.Ordinal);
        Assert.Contains("unexplained=False", record.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Booking.Error.", cut.Find(".bk-error-box").TextContent, StringComparison.Ordinal);
    }

    // #7012 — the GUEST surface's own routing for the launch-gate key, the second place the fix was
    // applied: _guestErrorKey flows through GuestErrorMessageFor, which falls through to ErrorMessageFor
    // for a tenant.* key, so a guest sees the same specific copy the signed-in error box does rather than
    // the generic system-fault line. Seeded via the guestError query param — the same door-redirect
    // convention the #6230/#6911 guest tests use — which reaches the rendered error box with no OTP
    // round-trip. Guards the review's concern: were the fall-through to ErrorMessageFor ever dropped, the
    // guest would silently get the generic copy and this goes red.
    [Fact]
    public void GuestSurface_LaunchGateRefusal_ShowsSpecificCopyNotGeneric()
    {
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(),
            $"/s/demo-studio/book/{SlotId}?guestPhone=%2B380671237005&guestName=Ada&guestError=tenant.booking_not_open");

        var box = cut.WaitForElement(".bk-error-box");
        Assert.Contains("Booking is not open yet.", box.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Something went wrong", box.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Booking.Error.", box.TextContent, StringComparison.Ordinal);
    }

    // #13818 (DEC-455, board SpaceBookSignedInCoupon) — the student sees their own discount before the booking, at the price the order will carry.
    [Fact]
    public void ACoupon_NamesItself_StrikesTheListPrice_AndTheKeyNamesThePriceWithIt()
    {
        var cut = RenderReady(trialPolicy: null, providerConnected: false, couponNow: () => 10);
        var list = PublicPriceDisplay.Format(FullPriceKopecks);
        var reduced = PublicPriceDisplay.Format(31_500);

        Assert.Equal("Your 10% discount", cut.Find("[data-testid=bk-coupon]").TextContent);
        Assert.Equal(list, cut.Find("s.bk-pay-way-amount--was").TextContent);
        Assert.Equal(reduced, cut.Find(".bk-pay-way-amount--free").TextContent);
        Assert.Contains(reduced, cut.Find(".bk-confirm-btn").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void NoCoupon_ShowsTheListPriceAlone()
    {
        var cut = RenderReady(trialPolicy: null, providerConnected: false, couponNow: () => null);

        Assert.Empty(cut.FindAll("[data-testid=bk-coupon], s.bk-pay-way-amount--was"));
        Assert.NotEmpty(cut.FindAll(".bk-pay-way-amount"));
    }

    [Fact]
    public void AMembershipVisit_TakesNoCoupon()
    {
        var cut = RenderReady(trialPolicy: null, hasMembership: true, couponNow: () => 10);

        Assert.NotEmpty(cut.FindAll(".bk-pay-ways"));
        Assert.Empty(cut.FindAll("[data-testid=bk-coupon], s.bk-pay-way-amount--was"));
    }

    // Spent on another class while the sheet stood open: nothing is booked at a price the student was not shown.
    [Fact]
    public async Task ACouponGoneByTheConfirm_BooksNothing_AndRedrawsTheListPrice()
    {
        int? percent = 10;
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var cut = RenderReady(trialPolicy: null, providerConnected: false, couponNow: () => percent);
        Assert.NotEmpty(cut.FindAll("[data-testid=bk-coupon]"));
        percent = null;

        await cut.Find(".bk-confirm-btn").ClickAsync(new());

        Assert.NotEmpty(cut.FindAll(".bk-error-box"));
        Assert.Empty(cut.FindAll("[data-testid=bk-coupon], s.bk-pay-way-amount--was"));
        Assert.NotEmpty(cut.FindAll(".bk-confirm-btn"));
    }

    private IRenderedComponent<BookingPage> RenderReady(
        TenantTrialPolicy? trialPolicy, IPaymentProviderCredentialResolver? credentialResolver = null,
        bool hasMembership = false, PaymentProvider connectedProvider = PaymentProvider.LiqPay,
        bool providerConnected = true, Exception? tenantStatusThrows = null,
        IPaymentProviderConnectionsClient? paymentsClient = null,
        bool individualSession = false, bool membershipCoversIndividual = false,
        bool bookingOpen = true, string? returnHref = null, bool changesAtConfirm = false, TenantTrialPolicy? trialPolicyAtConfirm = null,
        Func<bool>? membershipHeldNow = null, Func<int?>? couponNow = null)
    {
        AddSpacePageServices();
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient());
        Services.AddScoped<IEventDetailClient>(_ => new NoResumeEventDetailClient());

        // Optional pay-timing + a connected online provider so BookingPayFlow.Choice is resolved and the
        // pre-confirm price row (bk-pay-price) actually renders — under the default (Off) test fixture the
        // row is gated off entirely, which would make this fix untestable. `providerConnected: false`
        // (#5451) forces the StudioOnly collapse the other way — via NoProvider rather than a free class —
        // so a priced class's price row can be asserted under that cause too. `paymentsClient` (#5567)
        // overrides both when a test needs the resolver's ANSWER to differ between the page-load read and
        // the submit-time re-read, which neither fixed fake can express.
        Services.AddSingleton(paymentsClient ?? (providerConnected
            ? new ConnectedOptionalPayments(connectedProvider)
            : new DisconnectedOptionalPayments()));
        // #5570 — the confirm path's FIRST await inside its try, so a throw here lands in the catch with
        // no booking created: the pre-booking branch, which is the one that renders the error box.
        Services.AddScoped<ITenantStatusQuery>(_ =>
        {
            var status = Substitute.For<ITenantStatusQuery>();
            if (tenantStatusThrows is not null)
                status.GetStatusAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                    .Returns<Task<FlowOS.Modules.Platform.Domain.Tenants.TenantStatus?>>(_ => throw tenantStatusThrows);
            // #7012 — the confirm path now also asks IsBookingOpenAsync; default it open so every existing
            // confirm-path test keeps booking, and let a closed gate be driven explicitly (bookingOpen:false).
            // An unconfigured bool substitute returns false, which would silently close the gate on all of them.
            status.IsBookingOpenAsync(Arg.Any<TenantId>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                .Returns(bookingOpen);
            return status;
        });

        var policies = Substitute.For<ITenantTrialPolicyRepository>();
        policies.FindByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(trialPolicy);
        if (changesAtConfirm)
            policies.FindByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(trialPolicy, trialPolicyAtConfirm);
        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetConfirmedSlotIdsByClientAsync(
                Arg.Any<TenantId>(), Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.ClientId>(), Arg.Any<CancellationToken>())
            .Returns([]);
        var slots = Substitute.For<IScheduleSlotRepository>();
        Services.AddScoped(_ => new TrialEligibilityLookup(new GetTrialClassPolicyQueryHandler(policies), bookings, slots, new FlowOS.Modules.Attendance.Application.Queries.GetAttendedSlotIdsBySubjectInTenantQueryHandler(Substitute.For<FlowOS.Modules.Attendance.Application.Queries.IActOccurrenceRepository>()), Substitute.For<FlowOS.Modules.CRM.Application.Queries.IClientRepository>()));

        var clients = Substitute.For<IClientRepository>();
        // #4022 — a member is a returning client this actor is already linked to; FindByLinkedActorAsync is
        // the read-only lookup ResolveHasMembershipAsync uses (never ResolveOrCreateLinkedClientHandler,
        // which would mint one just to check).
        var linkedClient = hasMembership || membershipHeldNow is not null || couponNow is not null
            ? Client.CreateLinked(Tenant, new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(ActorId), "student@example.com")
            : null;
        clients.FindByLinkedActorAsync(Tenant, Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(linkedClient);
        Services.AddScoped(_ => clients);
        Services.AddScoped<IPaymentPayerResolver>(_ => new PaymentPayerResolver(clients));
        Services.AddScoped<BookingCouponCharge>();
        Services.AddSingleton(Substitute.For<IBookingRepository>());
        var coupons = Substitute.For<IDiscountCouponRepository>();
        if (couponNow is not null)
            coupons.FindUsableAsync(Tenant, linkedClient!.Id.Value, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                .Returns(_ => couponNow() is { } percent ? FlowOS.Modules.Payments.Domain.Aggregates.DiscountCoupon.Issue(Tenant, linkedClient.Id.Value, percent, Guid.NewGuid(), DateTimeOffset.UnixEpoch) : null);
        Services.AddSingleton(coupons);
        Services.AddScoped(sp => new ResolveOrCreateLinkedClientHandler(sp.GetRequiredService<IClientRepository>()));
        Services.AddScoped<FlowOS.Web.Booking.ILinkedClientCommandLookup>(_ => new FixedLinkedClientCommandLookup());
        // #6215 — see RenderWithLookup's own comment: @inject resolves these at component creation
        // regardless of state, so a signed-in Ready render needs them registered too even though it
        // never reaches the guest form.
        Services.AddScoped(sp => new ResolveOrCreateUnlinkedClientHandler(sp.GetRequiredService<IClientRepository>()));
        Services.AddScoped(sp => new FlowOS.Modules.CRM.Application.Commands.GiveMarketingConsentHandler(sp.GetRequiredService<IClientRepository>(), TimeProvider.System));
        Services.AddScoped(_ => new SendPhoneVerificationCodeHandler(
            Substitute.For<IPhoneVerificationCodeRepository>(), Substitute.For<ISmsSender>()));
        Services.AddScoped(_ => new VerifyPhoneVerificationCodeHandler(
            Substitute.For<IPhoneVerificationCodeRepository>(), Substitute.For<IAccountPhoneConfirmation>()));
        // #6246 — see RenderWithLookup's own comment: @inject resolves these regardless of state.
        Services.AddSingleton(new PublicBookingPhoneStandingRateLimiter(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build()));
        Services.AddScoped(_ => new PublicBookingCircuitClientIp());
        Services.AddScoped(_ => ConsentInForce());
        Services.AddScoped<IPlatformConsentStanding>(_ => new FixedConsentStanding(_asksConsentAgain));

        // Invoked only by a test that clicks Confirm (#3881); the price/badge tests below never do.
        Services.AddScoped(_ => _actorBooking);
        Services.AddScoped(_ => new CreateBookingHandler(PassThroughBookingRepository()));
        Services.AddScoped(_ => WaitlistRepository());
        Services.AddScoped(_ => new JoinWaitlistHandler(WaitlistRepository(), PassThroughBookingRepository()));
        Services.AddScoped(_ => new GenerateLiqPayCheckoutHandler(
            Substitute.For<IPaymentRepository>(),
            new OrderProvisioner(Substitute.For<IOrderRepository>()),
            Substitute.For<ILiqPaySignatureService>(),
            credentialResolver ?? Substitute.For<IPaymentProviderCredentialResolver>(),
            AlwaysProEntitlement(),
            NullLogger<GenerateLiqPayCheckoutHandler>.Instance));
        // #5047 — no online connection seeded here, so GenerateOnlineCheckoutHandler's resolver falls
        // through to LiqPay (its own default when nothing is Connected), preserving this fixture's
        // pre-#5047 behaviour exactly. Monobank routing itself is covered by GenerateOnlineCheckoutHandlerTests.
        Services.AddScoped(sp => new GenerateOnlineCheckoutHandler(
            new EmptyPaymentProviderConnectionRepository(),
            sp.GetRequiredService<GenerateLiqPayCheckoutHandler>(),
            new CreateMonobankInvoiceHandler(
                Substitute.For<IPaymentRepository>(), new OrderProvisioner(Substitute.For<IOrderRepository>()),
                Substitute.For<IMonobankApiClient>(), Substitute.For<IPaymentProviderCredentialResolver>(),
                new EmptyPaymentProviderConnectionRepository(), AlwaysProEntitlement())));
        Services.AddScoped(_ => new IsActorSlotInstructorHandler(
            Substitute.For<IScheduleSlotRepository>(), Substitute.For<IStudioInstructorRepository>()));
        Services.AddSingleton(new CouponedOrders(Substitute.For<IOrderRepository>()));
        Services.AddScoped(sp => new GetPaymentStatusByOrderIdQueryHandler(
            Substitute.For<IPaymentRepository>(), sp.GetRequiredService<CouponedOrders>().Orders));
        Services.AddScoped(_ => new GetBookingByIdQueryHandler(Substitute.For<IBookingRepository>()));

        var memberships = Substitute.For<IMembershipRepository>();
        // #12058 — membershipHeldNow: a membership that comes or goes while the page sits open; the read answers what the test holds at that moment.
        if ((hasMembership || membershipHeldNow is not null) && linkedClient is not null)
        {
            var membership = Membership.Create(
                Tenant, new MembershipClientId(linkedClient.Id.Value), "Monthly", visits: 8,
                DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddMonths(1),
                scope: membershipCoversIndividual ? PlanScope.Group | PlanScope.Individual : PlanScope.Group);
            memberships.GetByClientAsync(
                    Tenant, new MembershipClientId(linkedClient.Id.Value), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns(_ => membershipHeldNow is null || membershipHeldNow() ? [membership] : []);
        }
        Services.AddScoped(_ => new UsableMembershipLookup(
            new GetUsableMembershipQueryHandler(new GetUsableMembershipsQueryHandler(memberships)),
            Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>(), individualSession ? FixedSlotFormat.Individual : FixedSlotFormat.Group));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser())))
            .AddChildContent<BookingPage>(cps => cps
                .Add(p => p.Slug, "demo-studio")
                .Add(p => p.SlotId, SlotId)
                .Add(p => p.ReturnHref, returnHref)));

        cut.WaitForAssertion(() => Assert.Contains("bk-confirm-btn", cut.Markup));
        return cut.FindComponent<BookingPage>();
    }

    // #3881 — the branch that decides what a person is told about their own booking. `CreateBookingCommand`
    // commits BEFORE the checkout is generated, so a checkout refusal shown in the error box tells a booked
    // student their booking failed: they press Confirm again and are answered
    // `booking.duplicate_active_booking` for the booking they were just told had not worked. On a demo
    // tenant — whose credential refuses by construction — that was the guaranteed outcome of choosing to
    // pay online, which is the exact surface the issue was reported on.
    [Fact]
    public void OnlinePayRefusedAfterTheSeatIsHeld_ReportsTheBooking_NotAFailure()
    {
        var resolver = Substitute.For<IPaymentProviderCredentialResolver>();
        resolver.ResolveAsync(Arg.Any<ConnectionOwner>(), Arg.Any<PaymentProvider>(), Arg.Any<CancellationToken>())
            .Returns(new ResolvedProviderCredential(
                "priv", IsPlatformFallback: false, PublicKey: LiqPayCredential.Placeholder("demo_stand").PublicKey));

        // The confirm path reads the visitor's first-touch attribution through JS interop; no other test in
        // this class clicks Confirm, so nothing had configured it.
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;

        var cut = RenderReady(trialPolicy: null, credentialResolver: resolver);
        cut.Find(".bk-pay-way:not(.bk-pay-way--muted)").Click();
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        Assert.Contains("booked", cut.Find(".bk-pay-status").TextContent, StringComparison.OrdinalIgnoreCase);
        // The two halves of the trap, both gone: no failure framing, and nothing left to press twice.
        Assert.Empty(cut.FindAll(".bk-error-box"));
        Assert.Empty(cut.FindAll(".bk-confirm-btn"));
    }

    // #5567 — the production repro: the page loads under a studio with online payment Off (Confirm needs
    // no choice, plain "Confirm booking"), the owner then connects a provider and sets Required while the
    // page stays open, and the student presses the SAME button without a reload. Before this fix, Confirm
    // decided payOnline from the page-load snapshot (Off → no charge) and booked the class for free even
    // though every server-side input, read fresh, already said "online only". The charge must follow what
    // the studio has configured NOW, not what it was configured when the page was fetched.
    [Fact]
    public void Confirm_ResolvesPaymentFromTheCurrentPolicy_NotThePageLoadSnapshot()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;

        // A resolved credential with no public key — GenerateLiqPayCheckoutHandler refuses with
        // "payment.liqpay_public_key_missing" the moment the checkout branch is actually entered. That
        // refusal is the observable here: under the ORIGINAL bug, payOnline is false and this branch is
        // never reached at all, so a stale Off snapshot books for free with no payment status shown.
        // Reaching it — and being refused for a missing key, not by policy — is proof the fresh Required
        // read is what decided to charge.
        var resolver = Substitute.For<IPaymentProviderCredentialResolver>();
        resolver.ResolveAsync(Arg.Any<ConnectionOwner>(), Arg.Any<PaymentProvider>(), Arg.Any<CancellationToken>())
            .Returns(new ResolvedProviderCredential(PlaintextCredential: "", IsPlatformFallback: false, PublicKey: null));

        var payments = new PolicyChangesAfterLoadPayments(
            policyAfterChange: PaymentTimingPolicy.Required, connectedAfterChange: true);
        var cut = RenderReady(trialPolicy: null, credentialResolver: resolver, paymentsClient: payments);

        // The rendered form is exactly what a stale Off snapshot produces: no pay-choice controls, a plain
        // "Confirm booking" label — matching what the student actually saw before pressing it.
        Assert.Single(cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)"));
        Assert.DoesNotContain("By card", cut.Markup, StringComparison.Ordinal);

        cut.Find(".bk-confirm-btn").Click();

        // Book-then-pay: the seat is reserved, THEN the checkout is attempted — reaching that branch at
        // all is only possible if payOnline was true, i.e. the submit decided under the fresh Required
        // read, not the page-load Off snapshot. `_payRefusalKey` is what renders `.bk-pay-status`, and only
        // a refusal reached AFTER the booking exists sets it (an unattempted, free StudioOnly booking never
        // does) — so a booked student who was actually invited to pay is told which, not left to wonder.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        Assert.NotEmpty(cut.FindAll(".bk-pay-status"));
        Assert.Empty(cut.FindAll(".bk-error-box"));
    }

    // #5567 — a narrower change while the page sat open: Off → Optional (not Required), which moves the
    // resolved flow into Choice. Unlike OnlineRequired, Choice needs an answer only the student can give,
    // and they were never shown the question — the stale form rendered no radiogroup at all. Silently
    // picking a side here would be exactly the mismatch the fix exists to close, whichever side was picked
    // (online charges someone who never agreed to pay now; studio-only reproduces the original bug). The
    // submit must refuse and let the now-current form ask, rather than book under either guess.
    [Fact]
    public void Confirm_WhenTheCurrentPolicyNowNeedsAChoiceNeverShown_RefusesInstead_OfGuessingOrBookingFree()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;

        var payments = new PolicyChangesAfterLoadPayments(
            policyAfterChange: PaymentTimingPolicy.Optional, connectedAfterChange: true);
        var cut = RenderReady(trialPolicy: null, paymentsClient: payments);

        Assert.Single(cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)"));
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-error-box")));
        // Not booked, not redirected to checkout, and the form now shows what changed — the choice the
        // stale render never offered — so the student can actually answer it and try again.
        Assert.Empty(cut.FindAll(".bk-success-box"));
        Assert.NotEmpty(cut.FindAll(".bk-confirm-btn"));
        Assert.Equal(2, cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)").Count);
    }

    // A studio that connected Monobank (not LiqPay) still has an online rail (PaymentProviderRail.IsOnline)
    // and must still see "Оплатити зараз" — the check used to hardcode PaymentProvider.LiqPay and silently
    // fell back to studio-only for every other online provider (reported live: a host had Monobank
    // connected and PaymentTimingPolicy.Optional set, and students never saw a pay-now option).
    [Fact]
    public void OnlinePayOption_IsOffered_WhenOnlyMonobankIsConnected()
    {
        var cut = RenderReady(trialPolicy: null, connectedProvider: PaymentProvider.Monobank);

        // Two radio options render only when BookingPayFlow.Choice was resolved, i.e. an online provider
        // was recognised as connected — a StudioOnly flow (the bug) renders no radiogroup at all.
        Assert.Equal(2, cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)").Count);
    }

    [Fact]
    public void DiscountedTrial_PreConfirmPrice_IsTheDiscountedAmount_AndTheOtherWaysStayAtTheFullPrice()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks, DateTimeOffset.UtcNow);

        var cut = RenderReady(policy);

        var chosen = Assert.Single(cut.FindAll(".bk-pay-way.is-selected"));
        Assert.Contains("100\u00A0₴", chosen.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("350\u00A0₴", chosen.TextContent, StringComparison.Ordinal);
        var others = cut.FindAll(".bk-pay-way:not(.is-selected):not(.bk-pay-way--muted)");
        Assert.Equal(2, others.Count);
        Assert.All(others, w => Assert.Contains("350\u00A0₴", w.TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void DiscountedTrial_ShowsTheDiscountedBadge_NotTheFreeTrialBadge()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks, DateTimeOffset.UtcNow);

        var cut = RenderReady(policy);

        Assert.Contains(cut.FindAll(".bk-trial-badge"), b => b.TextContent.Trim() == "Discounted first class");
        Assert.DoesNotContain(cut.FindAll(".bk-trial-badge"), b => b.TextContent.Trim() == "Free trial");
    }

    // #7319 3b-1 — the badge stands inside the sheet, above the ways, once.
    [Fact]
    public void TrialBadge_StandsOnceInsideTheSheet()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks, DateTimeOffset.UtcNow);

        var cut = RenderReady(policy);

        Assert.Single(cut.FindAll(".bk-sheet .bk-trial-badge"));
    }

    // #7319 3b-1 (SpaceBookSignedIn, D52-S11) — the signed-in sheet names its consequence and asks nothing the account knows.
    [Fact]
    public void SignedInSheet_AsksForNoNameOrPhone_AndTheScrimLeadsBackToTheClasses()
    {
        var cut = RenderReady(trialPolicy: null);

        Assert.Empty(cut.FindAll("input"));
        Assert.Equal("/s/demo-studio/classes", cut.Find(".bk-sheet-scrim").GetAttribute("href"));
        Assert.Contains("Hatha Yoga", cut.Find(".bk-sheet-title").TextContent, StringComparison.Ordinal);
    }

    // #7319 3b-3 (DeskSpaceBook*): from 1024 the sheet is a panel with a «×» in its corner that leads where the scrim does.
    [Fact]
    public void SignedInSheet_HasACloseKeyThatLeadsWhereTheScrimDoes()
    {
        var cut = RenderReady(trialPolicy: null);

        var close = cut.Find(".bk-sheet-close");
        Assert.Equal(cut.Find(".bk-sheet-scrim").GetAttribute("href"), close.GetAttribute("href"));
        Assert.Equal("Close", close.GetAttribute("aria-label"));
    }

    // #8969 — the space page beneath the sheet is backdrop: a second open of a booking of the same space does not read it again.
    [Fact]
    public void TheSpacePageBeneathTheSheet_IsReadOnce_AcrossTwoOpensOfTheSameSpace()
    {
        RenderReady(trialPolicy: null);
        var home = Services.GetRequiredService<IStudioPublicHomeClient>();
        home.Received(1).GetAsync("demo-studio", Arg.Any<CancellationToken>());

        var second = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser())))
            .AddChildContent<BookingPage>(cps => cps
                .Add(p => p.Slug, "demo-studio")
                .Add(p => p.SlotId, SlotId)));
        second.WaitForAssertion(() => Assert.Contains("bk-confirm-btn", second.Markup));

        home.Received(1).GetAsync("demo-studio", Arg.Any<CancellationToken>());
    }

    // #7319 3b-2 — embedded over `/p`, the scrim leads back to that page and the page above keeps the head.
    [Fact]
    public void EmbeddedOverAPage_TheScrimLeadsBackThere_AndTheSheetKeepsNoHeadOfItsOwn()
    {
        var cut = RenderReady(trialPolicy: null, returnHref: "/p/ada");

        Assert.Equal("/p/ada", cut.Find(".bk-sheet-scrim").GetAttribute("href"));
        Assert.NotEmpty(cut.FindAll(".bk-sheet"));
    }

    // #7319 3b-2 — the seat made over `/p` is confirmed on the booking page's own address, carrying the booking.
    [Fact]
    public void EmbeddedOverAPage_AfterTheBooking_ContinuesOnTheBookingPagesOwnAddress()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var cut = RenderReady(trialPolicy: null, returnHref: "/p/ada");
        cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)")[1].Click();   // «На місці»: no checkout to open
        cut.Find(".bk-confirm-btn").Click();

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() => Assert.StartsWith($"http://localhost/s/demo-studio/book/{SlotId}?booked=", nav.Uri, StringComparison.Ordinal));
    }

    private static IPaymentProviderCredentialResolver DemoCredentialResolver()
    {
        var resolver = Substitute.For<IPaymentProviderCredentialResolver>();
        resolver.ResolveAsync(Arg.Any<ConnectionOwner>(), Arg.Any<PaymentProvider>(), Arg.Any<CancellationToken>())
            .Returns(new ResolvedProviderCredential(
                "priv", IsPlatformFallback: false, PublicKey: LiqPayCredential.Placeholder("demo_stand").PublicKey));
        return resolver;
    }

    // #10305 — the checkout is opened on the booking page's own address, where the confirmation and the provider's return live.
    // Opened over `/p` as well, it wrote a Pending payment the page then met as a «return from the provider»: «платіж обробляється»,
    // the seat held and no key to pay. So over `/p` the seat is made and nothing is opened; the own page offers the pay key.
    [Fact]
    public void EmbeddedOverAPage_PayingByCard_OpensNoCheckoutBeforeLeaving()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var resolver = DemoCredentialResolver();
        var cut = RenderReady(trialPolicy: null, credentialResolver: resolver, returnHref: "/p/ada");
        cut.Find(".bk-pay-way:not(.bk-pay-way--muted)").Click();   // «Карткою»
        cut.Find(".bk-confirm-btn").Click();

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() => Assert.StartsWith($"http://localhost/s/demo-studio/book/{SlotId}?booked=", nav.Uri, StringComparison.Ordinal));
        resolver.DidNotReceiveWithAnyArgs().ResolveAsync(default!, default, default);
    }

    // The control of the test above: on the booking page's own address the same choice does open the checkout, so the
    // «did not receive» there is not a resolver that is never asked.
    [Fact]
    public void OnTheOwnAddress_PayingByCard_OpensTheCheckout()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var resolver = DemoCredentialResolver();
        var cut = RenderReady(trialPolicy: null, credentialResolver: resolver);
        cut.Find(".bk-pay-way:not(.bk-pay-way--muted)").Click();
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => resolver.ReceivedWithAnyArgs().ResolveAsync(default!, default, default));
    }

    // #8074 (DEC-455) — a coupon that covers the whole class: the order owes nothing, so no checkout opens and the visitor reads that they are booked.
    [Fact]
    public void ACouponThatCoversTheClass_ReportsTheBooking_AndOpensNoCheckout()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var resolver = DemoCredentialResolver();
        var cut = RenderReady(trialPolicy: null, credentialResolver: resolver);
        var orders = Services.GetRequiredService<CouponedOrders>().Orders;
        orders.FindBySubjectRefAsync(Tenant, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
            Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), call.ArgAt<string>(1), 0, "Хатха",
                new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero)));

        cut.Find(".bk-pay-way:not(.bk-pay-way--muted)").Click();
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        Assert.Empty(cut.FindAll(".bk-error-box"));
        resolver.DidNotReceiveWithAnyArgs().ResolveAsync(default!, default, default);
    }

    private sealed record CouponedOrders(IOrderRepository Orders);

    [Fact]
    public void SignedInSheet_WithAChoiceOfWays_ChoosesNothingForTheVisitor_UntilTheyPick()
    {
        var cut = RenderReady(trialPolicy: null);

        Assert.Empty(cut.FindAll(".bk-pay-way.is-selected"));
        Assert.False(cut.Find(".bk-confirm-btn").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll("#bk-way-err"));

        cut.Find(".bk-confirm-btn").Click();

        Assert.Single(cut.FindAll("#bk-way-err"));
        Assert.Empty(cut.FindAll(".bk-pay-way.is-selected"));

        cut.Find(".bk-pay-way:not(.bk-pay-way--muted)").Click();

        Assert.Empty(cut.FindAll("#bk-way-err"));
        Assert.Single(cut.FindAll(".bk-pay-way.is-selected"));
        Assert.False(cut.Find(".bk-confirm-btn").HasAttribute("disabled"));
        Assert.Contains("Book & pay", cut.Find(".bk-confirm-btn").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void SignedInSheet_FreeFirstClass_IsChosenByDefault_BesideTheWaysToPay_AndTheButtonSaysFree()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Free, null, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));

        var cut = RenderReady(policy);

        var chosen = Assert.Single(cut.FindAll(".bk-pay-way.is-selected"));
        Assert.Contains("First class", chosen.TextContent, StringComparison.Ordinal);
        Assert.Contains("free", chosen.TextContent, StringComparison.Ordinal);
        Assert.Equal(4, cut.FindAll(".bk-pay-way").Count);   // the first class, card, on site, and the membership row, muted
        Assert.False(cut.Find(".bk-confirm-btn").HasAttribute("disabled"));
        Assert.Contains("Book for free", cut.Find(".bk-confirm-btn").TextContent, StringComparison.Ordinal);
    }

    // #9277 (SpaceBookSignedIn, D52-S11) — the first class is a way, not a verdict: choosing to pay books an ordinary class at the full price.
    [Fact]
    public async Task SignedInSheet_ChoosingToPay_InsteadOfTheFirstClass_ChoosesThatWayAtTheFullPrice()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Free, null, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));
        var cut = RenderReady(policy);

        await cut.FindAll(".bk-pay-way").Single(w => w.TextContent.Contains("By card", StringComparison.Ordinal)).ClickAsync(new());

        var chosen = Assert.Single(cut.FindAll(".bk-pay-way.is-selected"));
        Assert.Contains("By card", chosen.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Book for free", cut.Find(".bk-confirm-btn").TextContent, StringComparison.Ordinal);
        Assert.Contains("350\u00A0₴", cut.Find(".bk-confirm-btn").TextContent + chosen.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignedInSheet_ChoosingTheFirstClassAgain_TakesTheChoiceBack()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Free, null, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));
        var cut = RenderReady(policy);
        await cut.FindAll(".bk-pay-way").Single(w => w.TextContent.Contains("In person", StringComparison.Ordinal)).ClickAsync(new());

        await cut.FindAll(".bk-pay-way").First().ClickAsync(new());

        var chosen = Assert.Single(cut.FindAll(".bk-pay-way.is-selected"));
        Assert.Contains("First class", chosen.TextContent, StringComparison.Ordinal);
        Assert.Contains("Book for free", cut.Find(".bk-confirm-btn").TextContent, StringComparison.Ordinal);
    }

    // #9277 (SpaceBookSignedInDiscount) — with card and on-site both on offer, the student says how the discounted class is paid.
    [Fact]
    public async Task DiscountedFirstClass_WithBothWays_AsksHowItIsPaid_CardFirst_AndTheButtonNamesTheDiscountedAmount()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));
        var cut = RenderReady(policy);

        var seg = cut.FindAll(".bk-pay-seg-opt");
        Assert.Equal(2, seg.Count);
        Assert.Contains("By card", seg[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("is-selected", seg[0].ClassName, StringComparison.Ordinal);
        Assert.False(cut.Find(".bk-confirm-btn").HasAttribute("disabled"));

        await seg[1].ClickAsync(new());

        Assert.Contains("is-selected", cut.FindAll(".bk-pay-seg-opt")[1].ClassName, StringComparison.Ordinal);
        Assert.Contains("100\u00A0₴", cut.Find(".bk-confirm-btn").TextContent, StringComparison.Ordinal);
        Assert.Contains("First class", Assert.Single(cut.FindAll(".bk-pay-way.is-selected")).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DiscountedFirstClass_ChoosingToPayTheFullPrice_TakesTheSegmentAway_AndChoosingItAgainBringsItBack()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));
        var cut = RenderReady(policy);

        await cut.FindAll(".bk-pay-way").Single(w => w.TextContent.Contains("In person", StringComparison.Ordinal)).ClickAsync(new());

        Assert.Empty(cut.FindAll(".bk-pay-seg-opt"));
        var chosen = Assert.Single(cut.FindAll(".bk-pay-way.is-selected"));
        Assert.Contains("In person", chosen.TextContent, StringComparison.Ordinal);
        Assert.Contains("350\u00A0₴", cut.Find(".bk-confirm-btn").TextContent, StringComparison.Ordinal);

        await cut.FindAll(".bk-pay-way").First().ClickAsync(new());

        Assert.Equal(2, cut.FindAll(".bk-pay-seg-opt").Count);
        Assert.Contains("First class", Assert.Single(cut.FindAll(".bk-pay-way.is-selected")).TextContent, StringComparison.Ordinal);
    }

    // With one way to pay there is nothing to ask: no segment, and the chosen row says how it is paid.
    [Fact]
    public void DiscountedFirstClass_WithOneWay_HasNoSegment_AndTheRowSaysHowItIsPaid()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));

        var cut = RenderReady(policy, providerConnected: false);

        Assert.Empty(cut.FindAll(".bk-pay-seg-opt"));
        var chosen = Assert.Single(cut.FindAll(".bk-pay-way.is-selected"));
        Assert.Contains("First class", chosen.TextContent, StringComparison.Ordinal);
        Assert.Contains("pay on site", chosen.TextContent, StringComparison.Ordinal);
        Assert.Contains("100\u00A0₴", chosen.TextContent, StringComparison.Ordinal);
    }

    // A Free-mode first class asks nothing about how it is paid: there is nothing to pay.
    [Fact]
    public void FreeFirstClass_HasNoPaymentSegment()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Free, null, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));

        var cut = RenderReady(policy);

        Assert.Empty(cut.FindAll(".bk-pay-seg-opt"));
    }

    // #9277 — the offer the student ticked is gone by the time they confirm (they were a returning student after all, or the studio switched the
    // policy off): nothing is booked on the old reading, the sheet says so and shows what holds now.
    [Fact]
    public async Task SignedInSheet_WhenTheFirstClassOfferChangedBeforeConfirm_BooksNothing_AndWarns()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Free, null, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var cut = RenderReady(policy, changesAtConfirm: true, trialPolicyAtConfirm: null);

        await cut.Find(".bk-confirm-btn").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-error-box")));
        var box = cut.Find(".bk-error-box");
        Assert.Contains("first-class offer changed", box.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(cut.FindAll(".bk-pay-way"), w => w.TextContent.Contains("First class", StringComparison.Ordinal));
    }

    // Control: no trial policy at all — the page must still show the class's own full price, unchanged
    // by this fix, so a non-eligible booking is not accidentally discounted by it.
    [Fact]
    public void NoTrialPolicy_PreConfirmPrice_IsTheFullSlotPrice()
    {
        var cut = RenderReady(trialPolicy: null);

        Assert.Contains("350\u00A0₴", cut.Markup);
        Assert.Empty(cut.FindAll(".bk-trial-badge"));
    }

    // #4022 — the reported defect: a member saw the full slot price and a required pay-method choice for a
    // class their membership already covers, and Confirm with neither option picked did nothing. A usable
    // membership must replace both with a plain statement of coverage.
    [Fact]
    public void UsableMembership_ShowsCoverageMessage_NotPriceOrPayChoice()
    {
        var cut = RenderReady(trialPolicy: null, hasMembership: true);

        var way = Assert.Single(cut.FindAll(".bk-pay-way"));
        Assert.Contains("Membership", way.TextContent, StringComparison.Ordinal);
        Assert.Contains("covered", way.TextContent, StringComparison.Ordinal);
        Assert.Equal("true", way.GetAttribute("aria-checked"));
        Assert.DoesNotContain("350", cut.Find(".bk-sheet").TextContent, StringComparison.Ordinal);
    }

    // #6815 — a membership that excludes individual sessions is never offered for one (#6812), so the page
    // says so instead of showing an ordinary pay step to someone who holds a membership.
    [Fact]
    public void NonCoveringMembership_OnIndividualSession_SaysItDoesNotCover_AndKeepsPayStep()
    {
        var cut = RenderReady(trialPolicy: null, hasMembership: true, individualSession: true);

        var muted = cut.Find(".bk-pay-way--muted");
        // #10467 (D19-M3): the line names the area of the class — a one-to-one session here.
        Assert.Contains("doesn’t apply to one-to-one sessions", muted.TextContent, StringComparison.Ordinal);
        Assert.Equal("true", muted.GetAttribute("aria-disabled"));
        Assert.NotEmpty(cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)"));
    }

    // Controls — each condition of the note, varied one at a time: a covering plan, a group class, no membership.
    [Fact]
    public void CoveringMembership_OnIndividualSession_ShowsCoverage_NotTheNote()
    {
        var cut = RenderReady(trialPolicy: null, hasMembership: true, individualSession: true, membershipCoversIndividual: true);

        Assert.Contains("covered", cut.Find(".bk-pay-way").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".bk-pay-way--muted"));
    }

    [Fact]
    public void NonCoveringMembership_OnGroupClass_ShowsCoverage_NotTheNote()
    {
        var cut = RenderReady(trialPolicy: null, hasMembership: true);

        Assert.Empty(cut.FindAll(".bk-pay-way--muted"));
    }

    [Fact]
    public void NoMembership_OnIndividualSession_ShowsNoNote()
    {
        var cut = RenderReady(trialPolicy: null, hasMembership: false, individualSession: true);

        var muted = cut.Find(".bk-pay-way--muted");
        Assert.Contains("no active membership", muted.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("doesn’t apply", muted.TextContent, StringComparison.Ordinal);
    }

    // Control: without a usable membership, the price/pay-choice step still renders as before — this fix
    // must not hide it for every visitor, only a member.
    [Fact]
    public void NoMembership_ShowsPriceAndPayChoice_NotCoverageMessage()
    {
        var cut = RenderReady(trialPolicy: null, hasMembership: false);

        Assert.DoesNotContain("covered", cut.Find(".bk-sheet").TextContent, StringComparison.Ordinal);
        Assert.Equal(2, cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)").Count);
        Assert.Contains("350\u00A0₴", cut.Find(".bk-pay-way-amount").TextContent, StringComparison.Ordinal);
    }

    // The other half of the reported defect: Confirm must not require a pay-method choice a member was
    // never going to make — CanConfirm must be true immediately, with no way clicked.
    [Fact]
    public void UsableMembership_ConfirmIsEnabledWithoutPickingAPayMethod()
    {
        var cut = RenderReady(trialPolicy: null, hasMembership: true);

        Assert.False(cut.Find(".bk-confirm-btn").HasAttribute("disabled"));
    }

    // Confirming books successfully without ever opening an online checkout — PayFlow collapses to
    // StudioOnly for a member, so ConfirmAsync's payOnline is false and the LiqPay branch is never reached.
    // #7558 (board SpaceBookSignedInNewTerms) — a newer edition is in force than the one this person agreed to: one line between the ways and the action,
    // and the booking records the act against the edition in force.
    [Fact]
    public void SignedIn_NewEditionInForce_ShowsTheLine_AndTheBookingRecordsTheConsent()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        _asksConsentAgain = true;

        var cut = RenderReady(trialPolicy: null, hasMembership: true);
        var line = Assert.Single(cut.FindAll("[data-testid=consent-new-edition]"));
        Assert.Contains("href=\"/terms\"", line.InnerHtml, StringComparison.Ordinal);
        Assert.Contains("href=\"/privacy\"", line.InnerHtml, StringComparison.Ordinal);
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        _bookingRepository!.Received(1).AddAsync(
            Arg.Is<FlowOS.Modules.Booking.Domain.Entities.Booking>(b => b.Consent != null && b.Consent.TermsVersion == 3 && b.Consent.PolicyVersion == 2),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void SignedIn_AgreedToTheEditionInForce_ShowsNoLine_AndRecordsNothing()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        _asksConsentAgain = false;

        var cut = RenderReady(trialPolicy: null, hasMembership: true);
        Assert.Empty(cut.FindAll("[data-testid=consent-new-edition]"));
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        _bookingRepository!.Received(1).AddAsync(
            Arg.Is<FlowOS.Modules.Booking.Domain.Entities.Booking>(b => b.Consent == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void UsableMembership_Confirm_BooksDirectly_NeverOpensCheckout()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;

        var cut = RenderReady(trialPolicy: null, hasMembership: true);
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        Assert.Empty(cut.FindAll("form[action='https://www.liqpay.ua/api/3/checkout']"));
    }

    // #12058 — no membership when the sheet was drawn (card required), one by the time «Записатися» is pressed: the booking draws it
    // and no card checkout is opened. The credential has no public key, so a checkout that WAS attempted shows .bk-pay-status.
    [Fact]
    public void AMembershipThatAppearedWhileThePageWasOpen_IsDrawn_AndNoCheckoutIsOpened()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var held = false;
        var resolver = Substitute.For<IPaymentProviderCredentialResolver>();
        resolver.ResolveAsync(Arg.Any<ConnectionOwner>(), Arg.Any<PaymentProvider>(), Arg.Any<CancellationToken>())
            .Returns(new ResolvedProviderCredential(PlaintextCredential: "", IsPlatformFallback: false, PublicKey: null));
        var cut = RenderReady(trialPolicy: null, credentialResolver: resolver,
            paymentsClient: new ConnectedOptionalPayments(timing: PaymentTimingPolicy.Required), membershipHeldNow: () => held);
        Assert.Contains("By card", cut.Markup, StringComparison.Ordinal);

        held = true;
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        Assert.Empty(cut.FindAll(".bk-pay-status"));
        _bookingRepository!.Received(1).AddAsync(
            Arg.Is<FlowOS.Modules.Booking.Domain.Entities.Booking>(b => b.MembershipId != null), Arg.Any<CancellationToken>());
    }

    // #12058, the other way: the sheet said «covered by the membership», and by the press it no longer covers. Nothing is booked on the
    // old reading — the sheet says the terms changed and shows the pay ways.
    [Fact]
    public void AMembershipThatWentAwayWhileThePageWasOpen_BooksNothing_AndAsksAgain()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var held = true;
        var cut = RenderReady(trialPolicy: null,
            paymentsClient: new ConnectedOptionalPayments(timing: PaymentTimingPolicy.Required), membershipHeldNow: () => held);
        Assert.DoesNotContain("By card", cut.Markup, StringComparison.Ordinal);

        held = false;
        cut.Find(".bk-confirm-btn").Click();

        cut.WaitForAssertion(() => Assert.Contains("Payment options changed", cut.Find(".bk-error-box").TextContent, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".bk-success-box"));
        Assert.Contains("By card", cut.Markup, StringComparison.Ordinal);
        _bookingRepository!.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    // #5451 — the reported defect: a priced class whose pay-timing collapses to StudioOnly (here, because
    // no online provider is connected) reached Ready with no price stated anywhere, though the schedule
    // card one click earlier already showed it. The confirm screen is the commitment and must say at least
    // as much as the card that led to it.
    //
    // #5571 — the price is no longer the WHOLE story: before that fix, this exact fixture (priced,
    // NoProvider) rendered the price with no pay-choice controls AND no explanation beneath it — the
    // reported bug (a practitioner-owned class in a rail-connected studio looks identical to a broken
    // page). `.bk-pay-way-why` now carries the explanatory note for this reason too, same element the
    // OnlineRequired branch already used — asserted via `PayInPersonNote`'s own text, not the CSS class
    // alone, so a future reason sharing that class cannot pass this test by accident.
    [Fact]
    public void StudioOnlyCollapse_StillShowsPrice_AndExplainsWhyThereIsNoOnlineOption()
    {
        var cut = RenderReady(trialPolicy: null, providerConnected: false);

        Assert.Contains("350\u00A0₴", cut.Markup);
        Assert.Single(cut.FindAll(".bk-pay-way:not(.bk-pay-way--muted)"));
        Assert.Contains("pay in person", cut.Find(".bk-pay-way-why").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    // Confirm needs no pay-method choice under StudioOnly — same as the membership case, but here because
    // the resolver itself decided there is nothing to choose between, not because a membership overrode it.
    [Fact]
    public void StudioOnlyCollapse_ConfirmIsEnabledWithoutPickingAPayMethod()
    {
        var cut = RenderReady(trialPolicy: null, providerConnected: false);

        Assert.False(cut.Find(".bk-confirm-btn").HasAttribute("disabled"));
    }

    // #6354 — the production repro. The phone-code door books, signs the visitor in and lands here with
    // `?booked=` before any checkout exists. That marker is also the return-from-checkout one, and the Returned
    // branch used to answer it first: no payment row → «Оплату не завершено … оплатіть у студії», while the
    // owed-payment resume that would have offered the checkout was never reached.
    [Fact]
    public void LandedWithBookedButNoPaymentRow_AndMoneyOwed_OffersTheCheckout_NotANotPaidLine()
    {
        var bookingId = Guid.NewGuid();
        var eventDetail = OwnedBookingEventDetail(bookingId, owes: true);
        eventDetail.InitiateBookingPaymentAsync(
                SlotId, bookingId, Arg.Any<PlatformActorId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.example/invoice"));

        var cut = RenderLandedWithBooked(bookingId, eventDetail);

        cut.WaitForAssertion(() => Assert.Equal("https://pay.example/invoice", cut.Find("a.bk-confirm-btn").GetAttribute("href")));
        Assert.Empty(cut.FindAll(".bk-pay-status"));
    }

    // #10305 — the order is written by the booking's outbox event, so a visitor can land a moment before it exists («may be owed», no debt
    // yet). The page reads again and offers the checkout once the order is there, instead of «оплату не завершено» with no way to pay.
    [Fact]
    public void LandedWithBooked_BeforeTheOrderExists_WaitsForItAndOffersTheCheckout()
    {
        var bookingId = Guid.NewGuid();
        var eventDetail = Substitute.For<IEventDetailClient>();
        eventDetail.GetMyBookingIdAsync(SlotId, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns((Guid?)bookingId);
        var noOrderYet = new BookingPaymentState(BookingPayFlow.OnlineRequired, FullPriceKopecks, CanPay: true, HasOutstandingDebt: false);
        var owed = new BookingPaymentState(BookingPayFlow.OnlineRequired, FullPriceKopecks, CanPay: true, HasOutstandingDebt: true);
        eventDetail.GetBookingPaymentStateAsync(SlotId, bookingId, Arg.Any<CancellationToken>())
            .Returns(noOrderYet, noOrderYet, owed);
        eventDetail.InitiateBookingPaymentAsync(
                SlotId, bookingId, Arg.Any<PlatformActorId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.example/invoice"));

        var cut = RenderLandedWithBooked(bookingId, eventDetail);

        cut.WaitForAssertion(() => Assert.Equal("https://pay.example/invoice", cut.Find("a.bk-confirm-btn").GetAttribute("href")));
        Assert.Empty(cut.FindAll(".bk-pay-status"));
    }

    // #12055 — prod 2026-12-03: a held trial seat (order 300, class 500) came back to the pay step and read «Сплатіть 500 ₴».
    // The held-seat path opens its checkout before the trial is read, and the pay step re-derived its figure from the slot.
    // It names what the checkout charges: what the order owes.
    [Fact]
    public void LandedWithBooked_OwingTheTrialAmount_ThePayStepNamesTheOwedAmount_NotTheClassPrice()
    {
        var bookingId = Guid.NewGuid();
        var eventDetail = Substitute.For<IEventDetailClient>();
        eventDetail.GetMyBookingIdAsync(SlotId, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns((Guid?)bookingId);
        eventDetail.GetBookingPaymentStateAsync(SlotId, bookingId, Arg.Any<CancellationToken>())
            .Returns(new BookingPaymentState(BookingPayFlow.OnlineRequired, DiscountedPriceKopecks, CanPay: true, HasOutstandingDebt: true, OrderAmountDueKopecks: DiscountedPriceKopecks));
        eventDetail.InitiateBookingPaymentAsync(
                SlotId, bookingId, Arg.Any<PlatformActorId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.example/invoice"));
        var owed = PublicPriceDisplay.Format(DiscountedPriceKopecks);
        var classPrice = PublicPriceDisplay.Format(FullPriceKopecks);

        var cut = RenderLandedWithBooked(bookingId, eventDetail);

        cut.WaitForAssertion(() => Assert.Contains(owed, cut.Find(".bk-pay-prompt").TextContent, StringComparison.Ordinal));
        Assert.DoesNotContain(classPrice, cut.Find(".bk-pay-prompt").TextContent, StringComparison.Ordinal);
        Assert.Contains(owed, cut.Find("a.bk-confirm-btn").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(classPrice, cut.Find("a.bk-confirm-btn").TextContent, StringComparison.Ordinal);
    }

    // #12055 — the same figure on the LiqPay key, the other provider branch of the pay step.
    [Fact]
    public void LandedWithBooked_OwingTheTrialAmount_TheLiqPayKeyNamesTheOwedAmount()
    {
        var bookingId = Guid.NewGuid();
        var eventDetail = Substitute.For<IEventDetailClient>();
        eventDetail.GetMyBookingIdAsync(SlotId, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns((Guid?)bookingId);
        eventDetail.GetBookingPaymentStateAsync(SlotId, bookingId, Arg.Any<CancellationToken>())
            .Returns(new BookingPaymentState(BookingPayFlow.OnlineRequired, DiscountedPriceKopecks, CanPay: true, HasOutstandingDebt: true, OrderAmountDueKopecks: DiscountedPriceKopecks));
        eventDetail.InitiateBookingPaymentAsync(
                SlotId, bookingId, Arg.Any<PlatformActorId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new OnlineCheckoutResult(PaymentProvider.LiqPay, Guid.NewGuid(), "data", "signature", null));

        var cut = RenderLandedWithBooked(bookingId, eventDetail);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.bk-confirm-btn")));
        Assert.Contains(PublicPriceDisplay.Format(DiscountedPriceKopecks), cut.Find("button.bk-confirm-btn").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(PublicPriceDisplay.Format(FullPriceKopecks), cut.Find("button.bk-confirm-btn").TextContent, StringComparison.Ordinal);
    }

    // #6903 — opening a checkout writes a Pending payment, and the prerender runs OnParametersSetAsync before
    // the circuit's own pass does. A checkout opened by the prerender made the circuit's pass read that row as
    // a return from the provider and swap the pay button for «платіж обробляється»: the button flashed and went.
    [Fact]
    public void LandedWithBooked_WhilePrerendering_OpensNoCheckout()
    {
        var bookingId = Guid.NewGuid();
        var eventDetail = OwnedBookingEventDetail(bookingId, owes: true);

        var cut = RenderLandedWithBooked(bookingId, eventDetail, interactive: false);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".bk-pay-status")));
        Assert.Empty(cut.FindAll(".bk-confirm-btn"));
        eventDetail.DidNotReceive().InitiateBookingPaymentAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<PlatformActorId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // A FREE class through the same door is a plain confirmation — no payment line at all, since no payment
    // was ever in question.
    [Fact]
    public void LandedWithBookedOnAFreeClass_IsAPlainConfirmation()
    {
        var bookingId = Guid.NewGuid();

        var cut = RenderLandedWithBooked(bookingId, OwnedBookingEventDetail(bookingId, owes: false), priceKopecks: null);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        Assert.Empty(cut.FindAll(".bk-pay-status"));
        Assert.Empty(cut.FindAll(".bk-confirm-btn"));
    }

    // A priced class whose order has not been provisioned yet (the inline drain missed it) is "may be owed",
    // not "nothing owed": the unpaid seat is named, and where an online rail exists, with the way to pay it —
    // the class's own page, not «оплатіть у студії».
    [Fact]
    public void UnpaidSeat_WithNoOrderYet_OnAClassPayableOnline_LinksToTheClassPage()
    {
        var bookingId = Guid.NewGuid();

        var cut = RenderLandedWithBooked(bookingId, OwnedBookingEventDetail(bookingId, owes: false));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-pay-status")));
        var status = cut.Find(".bk-pay-status");
        Assert.Equal($"/me/event/{SlotId}", status.QuerySelector("a.bk-pay-retry")?.GetAttribute("href"));
        Assert.DoesNotContain("studio", status.TextContent, StringComparison.OrdinalIgnoreCase);
    }

    // A refused checkout would be refused again on the class page (same InitiateBookingPaymentAsync), so the
    // one way left to pay — at the studio — is what the student is told, with no link to a dead end.
    [Fact]
    public void UnpaidSeat_WhenOpeningTheCheckoutWasRefused_SaysPayAtTheStudio_WithNoLink()
    {
        var bookingId = Guid.NewGuid();
        var eventDetail = OwnedBookingEventDetail(bookingId, owes: true);
        eventDetail.InitiateBookingPaymentAsync(
                SlotId, bookingId, Arg.Any<PlatformActorId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<Task<OnlineCheckoutResult?>>(_ => throw new InvalidOperationException("payment.provider_not_connected"));

        var cut = RenderLandedWithBooked(bookingId, eventDetail);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-pay-status")));
        var status = cut.Find(".bk-pay-status");
        Assert.Null(status.QuerySelector("a.bk-pay-retry"));
        Assert.Contains("studio", status.TextContent, StringComparison.OrdinalIgnoreCase);
    }

    // Review of #6357 — a priced class whose studio takes the money at the desk (StudioOnly) owes, but never
    // online: «Оплату не завершено» would be the #6354 symptom under another policy. The order is provisioned
    // with a real debt here, so only the flow — not the balance — can tell this booking apart.
    [Fact]
    public void LandedWithBookedOnAPayAtStudioClass_IsAPlainConfirmation_NotANotPaidLine()
    {
        var bookingId = Guid.NewGuid();

        var cut = RenderLandedWithBooked(bookingId, OwnedBookingEventDetail(bookingId, owes: false), payments: new DisconnectedOptionalPayments());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-success-box")));
        Assert.Empty(cut.FindAll(".bk-pay-status"));
    }

    // #7268 — a signed-in visitor who already holds the seat is told so. Before, they got the ordinary form
    // and its Confirm key answered booking.duplicate_active_booking. Nothing is booked on this visit, so the
    // page must not announce a conversion either.
    [Fact]
    public void SignedInAndAlreadyBooked_IsToldSo_WithNoConfirmKeyAndNoConversionMarker()
    {
        var bookingId = Guid.NewGuid();

        var (cut, _) = RenderWithLookup(
            PricedLookup(), StudentUser(), eventDetail: OwnedBookingEventDetail(bookingId, owes: false),
            payments: new DisconnectedOptionalPayments());

        cut.WaitForAssertion(() => Assert.Equal("You're booked", cut.Find(".bk-success-title").TextContent));
        Assert.Empty(cut.FindAll(".bk-confirm-btn"));
        Assert.Empty(cut.FindAll("[data-track-event]"));
    }

    // #12032 — the Google link carries the place as &location=, the studio's name and the address its route goes to.
    [Fact]
    public void TheGoogleCalendarLink_CarriesTheStudiosAddressAsTheLocation()
    {
        var (cut, _) = RenderWithLookup(
            PricedLookup(), StudentUser(), eventDetail: OwnedBookingEventDetail(Guid.NewGuid(), owes: false),
            payments: new DisconnectedOptionalPayments(), napProfile: Nap);

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".bk-cal-row").Count));
        var href = cut.FindAll(".bk-cal-row")[0].GetAttribute("href");
        Assert.Contains("&location=" + Uri.EscapeDataString("Demo Studio, Khreshchatyk 1, Kyiv") + "&", href);
    }

    [Fact]
    public void TheGoogleCalendarLink_WithNoStudioAddress_NamesTheStudio()
    {
        var (cut, _) = RenderWithLookup(
            PricedLookup(), StudentUser(), eventDetail: OwnedBookingEventDetail(Guid.NewGuid(), owes: false),
            payments: new DisconnectedOptionalPayments());

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".bk-cal-row").Count));
        Assert.Contains("&location=" + Uri.EscapeDataString("Demo Studio") + "&", cut.FindAll(".bk-cal-row")[0].GetAttribute("href"));
    }

    // #9046 — Booked board: the confirmation offers the booking to a calendar and closes with «Done», not a
    // bare link back to the list.
    [Fact]
    public void SignedInAndAlreadyBooked_OffersTheCalendar_AndClosesWithDone()
    {
        var (cut, _) = RenderWithLookup(
            PricedLookup(), StudentUser(), eventDetail: OwnedBookingEventDetail(Guid.NewGuid(), owes: false),
            payments: new DisconnectedOptionalPayments());

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".bk-cal-row").Count));
        var rows = cut.FindAll(".bk-cal-row");
        Assert.StartsWith("https://calendar.google.com/calendar/render?action=TEMPLATE", rows[0].GetAttribute("href"));
        // D52-X53 (#11913): the event's description carries the absolute link to the class, whatever the studio is called.
        Assert.Contains(Uri.EscapeDataString($"/me/event/{SlotId}"), rows[0].GetAttribute("href"));
        Assert.Contains(Uri.EscapeDataString("http"), rows[0].GetAttribute("href"));
        Assert.EndsWith($"/book/{SlotId}/calendar.ics", rows[1].GetAttribute("href"));
        Assert.Equal(rows[1].GetAttribute("href"), rows[2].GetAttribute("href"));
        Assert.Equal("Done", cut.Find(".bk-back-link").TextContent.Trim());
    }

    // #9046 — BookingLink board: the confirmation names how long the booking can be cancelled for free, and the line
    // is the cancel itself (one tap, no reason — owner ruling 2026-10-29).
    [Fact]
    public void SignedInAndAlreadyBooked_NamesTheFreeCancelWindow_OnTheCancelLine()
    {
        var eventDetail = OwnedBookingEventDetail(Guid.NewGuid(), owes: false);
        var start = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        eventDetail.GetAsync(SlotId, Arg.Any<CancellationToken>()).Returns(new EventDetailViewModel(
            SlotId, "Hatha Yoga", start, start.AddHours(1), "Demo Studio", Guid.NewGuid(), "Teacher", null, 10, 5,
            "BookingOpen", null, null, CancellationWindow: TimeSpan.FromHours(4)));

        var (cut, _) = RenderWithLookup(PricedLookup(), StudentUser(), eventDetail: eventDetail,
            payments: new DisconnectedOptionalPayments());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bcl-link")));
        var line = cut.Find(".bcl-link");
        Assert.Equal("button", line.TagName.ToLowerInvariant());
        Assert.StartsWith("Cancel booking · free until", line.TextContent);
    }

    // The tap cancels under the fixed student code, and the page answers with CancelDone: «Booking cancelled», what
    // happens next, and the way back to the other classes. Nothing was paid, so there is no refund line.
    [Fact]
    public void TappingTheCancelLine_CancelsTheBooking_AndDrawsCancelDone()
    {
        var bookingId = Guid.NewGuid();
        var eventDetail = OwnedBookingEventDetail(bookingId, owes: false);
        var start = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        eventDetail.GetAsync(SlotId, Arg.Any<CancellationToken>()).Returns(new EventDetailViewModel(
            SlotId, "Hatha Yoga", start, start.AddHours(1), "Demo Studio", Guid.NewGuid(), "Teacher", null, 10, 5,
            "BookingOpen", null, null, CancellationWindow: TimeSpan.FromHours(4)));
        eventDetail.CancelAsync(SlotId, bookingId, "student_cancelled", Arg.Any<CancellationToken>())
            .Returns(CancelOutcome.Cancelled);
        var (cut, _) = RenderWithLookup(PricedLookup(), StudentUser(), eventDetail: eventDetail,
            payments: new DisconnectedOptionalPayments());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bcl-link")));

        cut.Find(".bcl-link").Click();

        cut.WaitForAssertion(() => Assert.Equal("Booking cancelled", cut.Find(".bk-success-title").TextContent));
        Assert.Equal(2, cut.FindAll(".bk-cancelled-row").Count);
        Assert.Contains("first in the queue", cut.Markup, StringComparison.Ordinal);
        Assert.EndsWith("/classes", cut.Find("a.bk-cancelled-cta").GetAttribute("href"));
        Assert.Empty(cut.FindAll(".bcl-link"));
    }

    // #11765 (board CancelDonePractitioner): on the actor route the cancelled state says the teacher alone sees it, no space client exists; off it (the flag off, a studio booking) the studio sees it as before.
    [Theory]
    [InlineData(true, "Olena can see the cancellation")]
    [InlineData(false, "Olena and the studio can see the cancellation")]
    public void CancelDone_OfAPractitionersClass_FollowsTheRoute_OnTheActorRouteTheTeacherAloneSeesIt(bool actorRoute, string expectedRow)
    {
        var bookingId = Guid.NewGuid();
        var eventDetail = OwnedBookingEventDetail(bookingId, owes: false);
        var start = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        eventDetail.GetAsync(SlotId, Arg.Any<CancellationToken>()).Returns(new EventDetailViewModel(
            SlotId, "Hatha Yoga", start, start.AddHours(1), "Demo Studio", Guid.NewGuid(), "Teacher", null, 10, 5,
            "BookingOpen", null, null, CancellationWindow: TimeSpan.FromHours(4)));
        eventDetail.CancelAsync(SlotId, bookingId, "student_cancelled", Arg.Any<CancellationToken>()).Returns(CancelOutcome.Cancelled);
        var priced = PricedLookup().Detail! with
        {
            Owner = SlotOwner.Practitioner(new PlatformActorId(Guid.NewGuid())),
            InstructorName = "Olena",
            ActorRoute = actorRoute,
        };
        var (cut, _) = RenderWithLookup(new PublicSlotLookup(priced, AlreadyStarted: false), StudentUser(), eventDetail: eventDetail, payments: new DisconnectedOptionalPayments());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bcl-link")));

        cut.Find(".bcl-link").Click();

        cut.WaitForAssertion(() => Assert.Equal("Booking cancelled", cut.Find(".bk-success-title").TextContent));
        var rows = cut.FindAll(".bk-cancelled-row").Select(e => e.TextContent).ToList();
        Assert.Contains(expectedRow, rows);
        Assert.Equal(actorRoute, !rows.Any(r => r.Contains("studio", StringComparison.OrdinalIgnoreCase)));
    }

    // A booking that was paid and is cancelled inside the free window also says what comes back.
    [Fact]
    public void TappingTheCancelLine_OnAPaidBooking_StatesTheRefund()
    {
        var bookingId = Guid.NewGuid();
        var eventDetail = OwnedBookingEventDetail(bookingId, owes: false);
        eventDetail.GetBookingPaymentStateAsync(SlotId, bookingId, Arg.Any<CancellationToken>())
            .Returns(new BookingPaymentState(BookingPayFlow.Choice, FullPriceKopecks, CanPay: false, HasOutstandingDebt: false,
                Mark: FlowOS.Web.Components.Shared.BookingPaymentMark.Paid, OrderAmountDueKopecks: 15000));
        var start = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        eventDetail.GetAsync(SlotId, Arg.Any<CancellationToken>()).Returns(new EventDetailViewModel(
            SlotId, "Hatha Yoga", start, start.AddHours(1), "Demo Studio", Guid.NewGuid(), "Teacher", null, 10, 5,
            "BookingOpen", null, null, CancellationWindow: TimeSpan.FromHours(4)));
        eventDetail.CancelAsync(SlotId, bookingId, "student_cancelled", Arg.Any<CancellationToken>())
            .Returns(CancelOutcome.Cancelled);
        var (cut, _) = RenderWithLookup(PricedLookup(), StudentUser(), eventDetail: eventDetail,
            payments: new DisconnectedOptionalPayments());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bcl-link")));

        cut.Find(".bcl-link").Click();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".bk-cancelled-row").Count));
        Assert.Contains("Refunding 150", cut.Find(".bk-cancelled-row").TextContent, StringComparison.Ordinal);
    }

    // After the window the line says the cancellation comes without a refund.
    [Fact]
    public void SignedInAndAlreadyBooked_PastTheFreeWindow_SaysTheCancellationHasNoRefund()
    {
        var eventDetail = OwnedBookingEventDetail(Guid.NewGuid(), owes: false);
        var soon = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        eventDetail.GetAsync(SlotId, Arg.Any<CancellationToken>()).Returns(new EventDetailViewModel(
            SlotId, "Hatha Yoga", soon, soon.AddHours(1), "Demo Studio", Guid.NewGuid(), "Teacher", null, 10, 5,
            "BookingOpen", null, null, CancellationWindow: TimeSpan.FromDays(36500)));

        var (cut, _) = RenderWithLookup(PricedLookup(), StudentUser(), eventDetail: eventDetail,
            payments: new DisconnectedOptionalPayments());

        cut.WaitForAssertion(() => Assert.Equal("Cancel without a refund", cut.Find(".bcl-link").TextContent));
    }

    // For a class that has already started there is no line at all — the positive half is the calendar rows
    // beside it, so a page that never rendered cannot pass.
    [Fact]
    public void SignedInAndAlreadyBooked_ForAClassThatStarted_OffersNoCancelLine()
    {
        var eventDetail = OwnedBookingEventDetail(Guid.NewGuid(), owes: false);
        var past = new DateTimeOffset(2020, 1, 1, 10, 0, 0, TimeSpan.Zero);
        eventDetail.GetAsync(SlotId, Arg.Any<CancellationToken>()).Returns(new EventDetailViewModel(
            SlotId, "Hatha Yoga", past, past.AddHours(1), "Demo Studio", Guid.NewGuid(), "Teacher", null, 10, 5,
            "BookingOpen", null, null, CancellationWindow: TimeSpan.FromHours(4)));

        var (cut, _) = RenderWithLookup(PricedLookup(), StudentUser(), eventDetail: eventDetail,
            payments: new DisconnectedOptionalPayments());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-cal-row")));
        Assert.Empty(cut.FindAll(".bcl-link"));
    }

    // The control for the test above: the same visitor with no booking still gets the form and its key.
    [Fact]
    public void SignedInWithNoBooking_StillGetsTheConfirmKey()
    {
        var (cut, _) = RenderWithLookup(PricedLookup(), StudentUser(), payments: new DisconnectedOptionalPayments());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-confirm-btn")));
        Assert.Empty(cut.FindAll(".bk-success-title"));
    }

    // #7268 — the class's own teacher is told at once; there is no Confirm key to walk into the refusal.
    // #12859 (boards SpaceBookOwnClass, DeskSpaceBookOwnClass) — it is the sheet without the booking form: one calm line and one key that opens the class itself; no card, no error box, no way to pay.
    [Fact]
    public void TheClassesOwnTeacher_IsToldTheyTeachIt_WithNoConfirmKey()
    {
        var instructor = FlowOS.Modules.Scheduling.Domain.Entities.StudioInstructor.Create(Tenant, "Olena");
        instructor.LinkActor(new PlatformActorId(ActorId));
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var slot = FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlot.CreateHistoricalFixture(
            Tenant, "Hatha Yoga", new TimeRange(start, start.AddHours(1)), 10, Discipline, HallId.New(), instructor.Id);
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(slot);
        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
            .Returns([instructor]);

        var (cut, _) = RenderWithLookup(
            PricedLookup(), StudentUser(), payments: new DisconnectedOptionalPayments(),
            slotInstructor: new IsActorSlotInstructorHandler(slots, instructors));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-sheet .bk-own-line")));
        Assert.Equal("You are teaching this class.", cut.Find(".bk-own-line").TextContent.Trim());
        var key = cut.Find("a.bk-own-open");
        Assert.Equal($"/me/event/{SlotId}", key.GetAttribute("href"));
        Assert.Equal("Open the class", key.TextContent.Trim());
        Assert.Empty(cut.FindAll(".bk-slot-card, .bk-error-box, .bk-pay-ways, button.bk-confirm-btn"));
    }

    // #7268 — the phone-code door signed the visitor in and its booking was refused: the page they land on states the reason instead of offering the form as if nothing had happened.
    [Fact]
    public void LandedFromTheDoorWithARefusal_ShowsTheReasonAboveTheForm()
    {
        var (cut, _) = RenderWithLookup(
            PricedLookup(), StudentUser(), startUri: $"/s/demo-studio/book/{SlotId}?guestError=tenant.booking_not_open",
            payments: new DisconnectedOptionalPayments());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-error-box")));
        Assert.NotEmpty(cut.FindAll(".bk-confirm-btn"));
    }

    // DEC-282 (D28-T1, T2; board SpaceBookTaken) — the account path: the door signed the person in and the last seat was gone. Not an error box: the plate, the way to other classes, and the key «Стати в чергу · ви N-а».
    [Fact]
    public async Task LandedFromTheDoorWithTheLastSeatGone_ShowsThePlate_AndTheQueueKeyWithThePosition_AndJoinsTheQueue()
    {
        _queuedAhead = 2;
        var eventDetail = Substitute.For<IEventDetailClient>();
        eventDetail.JoinWaitlistAsync(SlotId, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(RegisterOutcome.Waitlisted);
        var (cut, _) = RenderWithLookup(
            PricedLookup(), StudentUser(), startUri: $"/s/demo-studio/book/{SlotId}?guestError=booking.class_is_full",
            eventDetail: eventDetail, payments: new DisconnectedOptionalPayments());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-taken")));
        Assert.Empty(cut.FindAll(".bk-error-box"));
        Assert.Equal("/s/demo-studio/classes", cut.Find(".bk-taken-other").GetAttribute("href"));
        Assert.Contains("#3", cut.Find(".bk-confirm-btn").TextContent, StringComparison.Ordinal);

        await cut.Find(".bk-confirm-btn").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.Contains("#3", cut.Find(".bk-pay-status").TextContent, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".bk-confirm-btn"));
        await eventDetail.Received(1).JoinWaitlistAsync(SlotId, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>());
    }

    // DEC-282 (D28-T1, T2) — the no-account path: the code is spent and the unlinked client made when the last seat goes. The plate, the name and the phone kept (nothing to type again), the queue key with the position;
    // the key joins the queue AS that client, and a second press does not queue twice.
    [Fact]
    public async Task GuestWithoutAnAccount_WhenTheLastSeatGoesAfterTheCode_KeepsTheNameAndPhone_AndJoinsTheQueueAsTheSameClient()
    {
        var phone = AccountPhoneKey.TryCreate("+380671237888", out var key) ? key : throw new InvalidOperationException();
        var codes = Substitute.For<IPhoneVerificationCodeRepository>();
        codes.FindLatestAsync(phone, PhoneOtpPurpose.UnauthenticatedBooking, Arg.Any<CancellationToken>())
            .Returns(PhoneVerificationCode.Issue(phone, PhoneOtpPurpose.UnauthenticatedBooking, "123456", TimeProvider.System.GetUtcNow()));
        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.IsBookingOpenAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        _confirmedSeats = 10;
        _queuedAhead = 1;
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var (cut, _) = RenderWithLookup(
            new PublicSlotLookup(BookableDetail(), AlreadyStarted: false), AnonymousUser(), tenantStatus: tenantStatus, phoneCodes: codes);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bk-guest-form")));
        await cut.Find(".flow-switch").ClickAsync(new());

        await SubmitPhoneAsync(cut, "+380671237888", "Ada Lovelace");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=code]")));
        cut.Find("input[name=code]").Change("123456");
        await cut.Find(".bk-guest-form .bk-confirm-btn").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bk-taken")));
        Assert.Empty(cut.FindAll(".bk-error-box"));
        Assert.Equal("Ada Lovelace", cut.Find("input[name=fullname]").GetAttribute("value"));
        Assert.Contains("380671237888", cut.Find("input[name=phone]").GetAttribute("value")!.Replace(" ", string.Empty), StringComparison.Ordinal);
        Assert.NotNull(cut.Find("input[name=phone]").GetAttribute("readonly"));
        Assert.Contains("#2", cut.Find(".bk-confirm-btn").TextContent, StringComparison.Ordinal);

        await cut.Find(".bk-confirm-btn").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.Contains("#2", cut.Find(".bk-pay-status").TextContent, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".bk-confirm-btn"));
        await WaitlistRepository().Received(1).AddAsync(Arg.Is<FlowOS.Modules.Booking.Domain.Entities.WaitlistEntry>(e => e.SubjectKind == FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client), Arg.Any<CancellationToken>());
    }

    private static PublicSlotLookup PricedLookup() => new(new PublicSlotDetail(
        SlotId, "Hatha Yoga", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
        10, 5, "Demo Studio", Tenant, SlotOwner.Studio(Tenant), FullPriceKopecks, Discipline), AlreadyStarted: false);

    private static IEventDetailClient OwnedBookingEventDetail(Guid bookingId, bool owes)
    {
        var eventDetail = Substitute.For<IEventDetailClient>();
        eventDetail.GetMyBookingIdAsync(SlotId, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns((Guid?)bookingId);
        eventDetail.GetBookingPaymentStateAsync(SlotId, bookingId, Arg.Any<CancellationToken>())
            .Returns(new BookingPaymentState(BookingPayFlow.Choice, FullPriceKopecks, CanPay: owes, HasOutstandingDebt: owes));
        return eventDetail;
    }

    // Signed in, owning a booking for this slot, with no order behind it — what the phone-code door leaves.
    private IRenderedComponent<BookingPage> RenderLandedWithBooked(
        Guid bookingId, IEventDetailClient eventDetail, IPaymentProviderConnectionsClient? payments = null,
        long? priceKopecks = FullPriceKopecks, bool interactive = true)
    {
        AddSpacePageServices();
        var linkedClient = Client.CreateLinked(Tenant, new PlatformActorId(ActorId), "student@example.com");
        var clients = Substitute.For<IClientRepository>();
        clients.FindByLinkedActorAsync(Tenant, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(linkedClient);

        var booking = FlowOS.Modules.Booking.Domain.Entities.Booking.Create(
            Tenant, new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(linkedClient.Id.Value),
            new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(SlotId),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddDays(1), nowUtc: DateTimeOffset.UtcNow);
        var bookingLookup = Substitute.For<IBookingRepository>();
        bookingLookup.FindAsync(Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.BookingId>(), Tenant, Arg.Any<CancellationToken>())
            .Returns(booking);

        var lookup = new PublicSlotLookup(new PublicSlotDetail(
            SlotId, "Hatha Yoga", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, 5, "Demo Studio", Tenant, SlotOwner.Studio(Tenant), priceKopecks, Discipline), AlreadyStarted: false);

        var (cut, _) = RenderWithLookup(
            lookup, StudentUser(), startUri: $"/s/demo-studio/book/{SlotId}?booked={bookingId}",
            eventDetail: eventDetail, payments: payments, clientRepository: clients, bookingLookup: bookingLookup,
            interactive: interactive);
        return cut;
    }

    private sealed class FakePublicScheduleClient : IPublicScheduleClient
    {
        public Task<FlowOS.Web.Scheduling.CatalogSchedule> GetCatalogScheduleAsync(FlowOS.Web.Scheduling.CatalogScheduleRequest request, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Scheduling.CatalogSchedule(new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>(), new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>()));

        public Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial)> GetPublicCalendarAsync(
            string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<PublicClassSlot>, TrialClassPolicyResult)>(("Demo Studio", [], TrialClassPolicyResult.Disabled));

        public Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<AvailableSlotDto>)>(("Demo Studio", []));

        public Task<PublicSlotLookup> GetSlotDetailAsync(string tenantSlug, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(new PublicSlotLookup(new PublicSlotDetail(
                SlotId, "Hatha Yoga", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
                10, 5, "Demo Studio", Tenant, SlotOwner.Studio(Tenant), FullPriceKopecks, Discipline), AlreadyStarted: false));

        public Task<StudioNapProfile?> GetStudioNapProfileAsync(string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<StudioNapProfile?>(null);

        public Task<string?> GetStudioFeedSubscribeUrlAsync(
            string tenantSlug, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);

        public Task<IReadOnlyList<PublicPractitionerSessionDto>> GetUpcomingClassesByInstructorAsync(
            Guid instructorActorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PublicPractitionerSessionDto>>([]);
    }

    // The page always checks for a resumable owed payment / a returned booking before rendering Ready; a
    // newcomer with no prior booking answers null to both, same as a real first-time visitor.
    private sealed class NoResumeEventDetailClient : IEventDetailClient
    {
        public Guid? HeldBookingId { get; init; }

        // #4344 — production's own window, not a convenient one: a stub returning Zero would let every
        // fixture keep its cancel key and hide the gate this suite is meant to exercise.
        public TimeSpan CancellationWindow => TimeSpan.FromHours(24);

        public Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<EventDetailViewModel?>(null);
        public Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, BookingPayTiming timing, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<bool> HasUsableMembershipAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        // #5569 — BookingPage resolves its own PayFlow inline; this member belongs to EventDetail's booking
        // step and is unreachable from this suite, so it refuses like every other unused member here.
        public Task<BookingPayFlow> GetBookingPayFlowAsync(Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<RegisterOutcome> JoinWaitlistAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<Guid?> GetMyBookingIdAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
            => Task.FromResult(HeldBookingId);
        public Task<(bool IsTrial, bool IsDiscounted)> IsMyBookingTrialAsync(Guid slotId, Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CancelOutcome> CancelAsync(Guid slotId, Guid bookingId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Booking.TrialEligibility> GetTrialEligibilityAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<BookingPaymentState?> GetBookingPaymentStateAsync(Guid slotId, Guid bookingId, CancellationToken cancellationToken)
            => HeldBookingId is null ? throw new NotSupportedException() : Task.FromResult<BookingPaymentState?>(null);
        public Task<OnlineCheckoutResult?> InitiateBookingPaymentAsync(
            Guid slotId, Guid bookingId, PlatformActorId actor, string callbackUrl, string monobankWebHookUrl,
            string returnUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<OnlineCheckoutResult?> InitiateGuestBookingPaymentAsync(string token, string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken ct)
            => Task.FromResult<OnlineCheckoutResult?>(null);
        public Task<FlowOS.Web.Practitioner.PractitionerCalendarConflictDto?> GetCalendarConflictAsync(Guid slotId, PlatformActorId instructorActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Web.Practitioner.PractitionerCalendarConflictDto?>(null);
    }

    private sealed class ConnectedOptionalPayments(PaymentProvider connected = PaymentProvider.LiqPay, PaymentTimingPolicy timing = PaymentTimingPolicy.Optional) : IPaymentProviderConnectionsClient
    {
        // #4337 — the connect-time Pro gate is about the SETTINGS surface; this fixture is a studio that
        // already has a live online connection, so it is Pro.
        public Task<bool> IsProAsync(PaymentsSubject subject, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(PaymentsSubject subject, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PaymentProviderConnectionDto>>([
                new PaymentProviderConnectionDto(
                    Guid.NewGuid(), connected.ToString(), "Connected", 1,
                    null, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null)
            ]);

        public Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(timing);

        public Task<PaymentsAdminResult> ConnectAsync(PaymentsSubject subject, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> RotateAsync(PaymentsSubject subject, PaymentProvider provider, string newCredential, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        // #6427 — MonobankTerminal's own connect/rotate; none of these fakes exercise it.
        public Task<PaymentsAdminResult> ConnectMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> RotateMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> UpdatePayoutAsync(PaymentsSubject subject, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> DisconnectAsync(PaymentsSubject subject, PaymentProvider provider, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Modules.Payments.Application.Queries.TrialClassPolicyResult> GetTrialClassPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> SetTrialClassPolicyAsync(Guid tenantId, bool enabled, FlowOS.Modules.Payments.Domain.ValueObjects.TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // #5451 — no online provider connected at all, whatever the policy: `BookingPaymentFlowResolver`
    // collapses this to StudioOnly via NoProvider, the same terminal flow a policy of Off produces, but for
    // a different reason. Used to prove the price row survives the StudioOnly collapse regardless of which
    // of the resolver's three causes produced it — not only the ClassNotPriced one, where showing no price
    // is correct.
    private sealed class DisconnectedOptionalPayments : IPaymentProviderConnectionsClient
    {
        public Task<bool> IsProAsync(PaymentsSubject subject, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(PaymentsSubject subject, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PaymentProviderConnectionDto>>([]);

        public Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(PaymentTimingPolicy.Optional);

        public Task<PaymentsAdminResult> ConnectAsync(PaymentsSubject subject, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> RotateAsync(PaymentsSubject subject, PaymentProvider provider, string newCredential, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        // #6427 — MonobankTerminal's own connect/rotate; none of these fakes exercise it.
        public Task<PaymentsAdminResult> ConnectMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> RotateMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> UpdatePayoutAsync(PaymentsSubject subject, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> DisconnectAsync(PaymentsSubject subject, PaymentProvider provider, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Modules.Payments.Application.Queries.TrialClassPolicyResult> GetTrialClassPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> SetTrialClassPolicyAsync(Guid tenantId, bool enabled, FlowOS.Modules.Payments.Domain.ValueObjects.TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // #5567 — the page reads timing policy and provider connection TWICE now: once in
    // OnParametersSetAsync (page load) and once in ConfirmAsync (submit). Every fixture above answers the
    // same way both times, which cannot exercise the bug — a stale page-load snapshot is indistinguishable
    // from a fresh one unless the answer actually changes between the two reads. This fake starts as the
    // studio the repro opens against (Off, nothing connected — a plain, no-charge booking) and switches to
    // whatever the test configures from the SECOND call of each method onward, standing in for the studio
    // owner changing settings while the student's page sits open.
    private sealed class PolicyChangesAfterLoadPayments(
        PaymentTimingPolicy policyAfterChange, bool connectedAfterChange,
        PaymentProvider connectedProvider = PaymentProvider.LiqPay) : IPaymentProviderConnectionsClient
    {
        private int _policyCalls;
        private int _connectionCalls;

        public Task<bool> IsProAsync(PaymentsSubject subject, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(++_policyCalls == 1 ? PaymentTimingPolicy.Off : policyAfterChange);

        public Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(PaymentsSubject subject, CancellationToken cancellationToken)
        {
            var connected = ++_connectionCalls == 1 ? false : connectedAfterChange;
            return Task.FromResult<IReadOnlyList<PaymentProviderConnectionDto>>(connected
                ?
                [
                    new PaymentProviderConnectionDto(
                        Guid.NewGuid(), connectedProvider.ToString(), "Connected", 1,
                        null, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null)
                ]
                : []);
        }

        public Task<PaymentsAdminResult> ConnectAsync(PaymentsSubject subject, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> RotateAsync(PaymentsSubject subject, PaymentProvider provider, string newCredential, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        // #6427 — MonobankTerminal's own connect/rotate; none of these fakes exercise it.
        public Task<PaymentsAdminResult> ConnectMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> RotateMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> UpdatePayoutAsync(PaymentsSubject subject, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> DisconnectAsync(PaymentsSubject subject, PaymentProvider provider, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Modules.Payments.Application.Queries.TrialClassPolicyResult> GetTrialClassPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> SetTrialClassPolicyAsync(Guid tenantId, bool enabled, FlowOS.Modules.Payments.Domain.ValueObjects.TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}

// #5570 — records what the page logged, so the two tests above can assert on a real log line rather than
// on a substitute's received-calls list: the assertion then holds whatever logger the component injects.
file sealed class CapturingLoggerProvider : ILoggerProvider
{
    public List<(LogLevel Level, string Message)> Records { get; } = [];

    public ILogger CreateLogger(string categoryName) => new Recorder(Records);

    public void Dispose() { }

    private sealed class Recorder(List<(LogLevel, string)> records) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => records.Add((logLevel, formatter(state, exception)));
    }
}
