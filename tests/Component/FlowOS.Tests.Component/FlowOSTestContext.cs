using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Billing;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.Tests.Component;

public abstract class FlowOSTestContext : BunitContext
{
    // DEC-457 — a visitor of these tests has no request, so no country, and a «Новини» switch starts off; a test about the default names a country here before it renders.
    protected void UseVisitorCountry(string country)
    {
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        context.Request.Headers["CF-IPCountry"] = country;
        Services.AddScoped(_ => new FlowOS.Web.Booking.NewsSwitchDefault(new VisitorRequest(context)));
    }

    private sealed class VisitorRequest(Microsoft.AspNetCore.Http.HttpContext? context) : Microsoft.AspNetCore.Http.IHttpContextAccessor
    {
        public Microsoft.AspNetCore.Http.HttpContext? HttpContext { get; set; } = context;
    }

    // #13976 — what the page told after a booking or a purchase.
    internal FakeAdConversions AdConversions { get; } = new();

    // #7789 — the booked sheet reads the student's own note; a test that is not about it gets «no row».
    protected FlowOS.Web.Booking.IBookingStudentNoteClient StudentNotes { get; } = NSubstitute.Substitute.For<FlowOS.Web.Booking.IBookingStudentNoteClient>();

    private sealed class NoNearbyClasses : FlowOS.Web.Feed.ICalendarNearbyClient
    {
        public Task<IReadOnlyList<FlowOS.Web.Components.Shared.IEventFeedItem>> GetAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FlowOS.Web.Components.Shared.IEventFeedItem>>([]);
    }

    // The broker every page in this context hears from; a test that signs a person in builds its own CircuitLiveSignals over it.
    protected FlowOS.BuildingBlocks.Application.LiveSignals.ILiveSignals LiveBroker { get; }

    // A page that carries FlowFormSummary asks the browser for the page order of its invalid fields (js/form-order.js) after a submit with errors. A page test that
    // submits an invalid form says the browser cannot answer — the same JSException a dropped connection gives — and the summary keeps the order of drawing.
    // A test of the ordering itself configures the module its own way (FlowFormSummaryTests).
    protected void BrowserCannotOrderFormFields() =>
        JSInterop.SetupModule($"./js/form-order.js?v={FlowOS.Web.AssetVersion.Current}")
            .Setup<string[]>("orderByDocument", _ => true)
            .SetException(new Microsoft.JSInterop.JSException("no script"));


    // #3546 — today AS THE STUDIO SEES IT. Calendar surfaces window the week and month in studio time,
    // so a fixture seeded from DateTime.UtcNow.Date lands on a different day for the three hours either
    // side of midnight in Kyiv — and on a Monday it lands in the PREVIOUS WEEK, which no amount of
    // correct component code can render. Seed calendar fixtures from this, never from UtcNow.
    // The same StudioTime the suite registers in DI, so a fixture and the component under test read the
    // studio day off ONE clock. Two instances of this computation drifting apart is the whole of #3546,
    // #3747 and #5253.
    protected static readonly FlowOS.Web.Scheduling.StudioTime StudioClock =
        new(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());

    protected static DateOnly StudioToday => DateOnly.FromDateTime(StudioClock.Today);

    // Now, on the studio's wall clock — the frame every calendar fixture must seed in.
    protected static DateTime StudioNow => StudioClock.ToDisplay(DateTimeOffset.UtcNow).DateTime;

    // A class that starts an hour from now, for a test that needs a row the calendar's default «Майбутні» still draws. A fixed hour of today
    // (noon, 10:00Z) is past by the afternoon and the row drops out — the suite went red every day from that hour (#8299, #8322). An hour from now
    // can already be tomorrow (the last hour of the studio day, #8415) or next Monday, which the current week does not draw (#2604's week border);
    // the component's clock is pinned to the start of the studio day, so any instant of today is still upcoming. The row therefore stays inside
    // today's studio day: an hour from now, else a minute from now, else now.
    protected static DateTimeOffset ComingUpUtc() => ComingUpUtc(DateTimeOffset.UtcNow);

    protected static DateTimeOffset ComingUpUtc(DateTimeOffset now)
    {
        var today = StudioDayOf(now);
        return new[] { now.AddHours(1), now.AddMinutes(1) }.FirstOrDefault(c => StudioDayOf(c) == today, now);

        static DateOnly StudioDayOf(DateTimeOffset instant) => DateOnly.FromDateTime(StudioClock.ToDisplay(instant).DateTime);
    }

    // For a test that is ABOUT the wall clock — a class that ended a minute ago, one that starts in two days: StudioTime on the real clock, replacing the
    // suite's default (the start of the studio day, #8330). Call it before the first render.
    protected void UseWallClock() =>
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()));

    // The start of the studio's today, expressed in UTC: the day is read off the wall clock, the instant is pinned to its first moment.
    private sealed class StartOfStudioDayClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            var display = StudioClock.ToDisplay(DateTimeOffset.UtcNow);
            return new DateTimeOffset(display.Date, display.Offset).ToUniversalTime();
        }
    }

    // A studio-clock regression (#3058, #5253, #5260) is invisible on any real host except for a few
    // hours a day, so a test that pins StudioTime to an instant AWAY from the real "today" is what makes
    // the bug fail loudly instead of passing by coincidence. Shared here rather than reimplemented per
    // test file (StudioClassesPageTests, FlowCardTests, FlowDateTimeFieldTests each needed one).
    protected sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>
    /// #3002 — every render in this suite is checked for dead scoped CSS and CSP-stripped inline styles
    /// (<see cref="ScopedCssRenderGuard"/>). It shadows bUnit's <c>Render</c> on purpose: all 340 call
    /// sites live in classes deriving from this one, so the guard covers the whole suite with no registry
    /// of components and no per-test opt-in, and it grows automatically as the suite does. The facts it
    /// checks exist ONLY in rendered markup — no diff and no build artifact contains them.
    /// </summary>
    protected new IRenderedComponent<TComponent> Render<TComponent>(
        Action<ComponentParameterCollectionBuilder<TComponent>>? parameterBuilder = null)
        where TComponent : IComponent
    {
        var rendered = parameterBuilder is null
            ? base.Render<TComponent>()
            : base.Render(parameterBuilder);

        // A component may legitimately render NOTHING (a gate that hides its content, an empty state that
        // omits its own box). There is no markup to judge, which is not the same as markup that failed —
        // so skip it rather than reaching into an empty sequence, which is what the first version did.
        foreach (var node in rendered.Nodes)
            ScopedCssRenderGuard.Verify(node);

        return rendered;
    }

    // #6172 — the feed has no search box of its own any more: a filter reaches it as ?q= from the header
    // search (FlowHeaderSearch → /me/feed?group=…&q=…). Navigating while FeedPage is mounted is exactly
    // what the header search does, so this is the real path, not a shortcut around it.
    protected void SearchFeedFor(string query)
    {
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("q", query));
    }

    // The calendar's own module, kept so a test can see what the component asked of it (a scroll, a placement).
    protected BunitJSModuleInterop CalendarModule { get; }

    protected BunitJSModuleInterop HallDaysModule { get; }

    // The request a page reads its cookies, headers and address from: the first prerender of the host. Call before Render.
    protected void AttachRequest(Microsoft.AspNetCore.Http.HttpContext http) =>
        Services.GetRequiredService<FlowOS.Web.PlatformServices.HttpRequestContext>().Attach(http);

    protected FlowOSTestContext()
    {
        // DEC-457 — no request, no country: the «Новини» switch of a booking form starts off unless a test calls UseVisitorCountry.
        Services.AddScoped(_ => new FlowOS.Web.Booking.NewsSwitchDefault(new VisitorRequest(null)));
        // #10677 — the signed-in shell asks the browser to keep a push subscription alive (PushSubscriptionKeeper); a test that does not care lets it answer nothing.
        JSInterop.SetupVoid("flowosEnsurePushOnStart").SetVoidResult();
        // #10677 layer 2b — the «Потребує дії» block asks what this device says about push; by default a test device cannot do push, so no row.
        JSInterop.Setup<string>("flowosPushState").SetResult("unsupported");
        JSInterop.Setup<bool>("flowosPushTodoHidden").SetResult(false);

        // FlowCalendar imports its swipe module on first render; every page hosting one would otherwise
        // fail on the unplanned import. Loose because the gesture itself needs a real touch device —
        // FlowCalendarTests drives the JSInvokable it calls instead.
        CalendarModule = JSInterop.SetupModule($"./js/flow-calendar.js?v={FlowOS.Web.AssetVersion.Current}");
        CalendarModule.Mode = JSRuntimeMode.Loose;
        // #7603 — «Зали» imports its day-swipe module the same way; SpaceHallsViewTests drives the JSInvokable it calls.
        HallDaysModule = JSInterop.SetupModule($"./js/hall-days-swipe.js?v={FlowOS.Web.AssetVersion.Current}");
        HallDaysModule.Mode = JSRuntimeMode.Loose;
        var calendarPrefs = JSInterop.SetupModule($"./js/calendar-prefs.js?v={FlowOS.Web.AssetVersion.Current}");
        // #8201 — the week grid's visible hours are «auto» unless a test plans getHours itself.
        calendarPrefs.Setup<string?>("getHours").SetResult(null);
        calendarPrefs.SetupVoid("setHours", _ => true).SetVoidResult();
        // #8459 — the calendar filter starts empty and its save is accepted unless a test plans them itself.
        calendarPrefs.Setup<string?>("getFilter").SetResult(null);
        calendarPrefs.SetupVoid("setFilter", _ => true).SetVoidResult();
        // SocialLinks (#7051) asks for focus on the field a key click just opened; any body that hosts it (the personal
        // and studio profile) would otherwise fail on an unplanned import the moment a test opens a key.
        JSInterop.SetupModule($"./js/story-card.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule($"./js/social-links.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
        // Radzen 13 creates a data grid through a script call that hands back a JS object.
        JSInterop.SetupModule(invocation => invocation.Identifier == "Radzen.createDataGrid").Mode = JSRuntimeMode.Loose;

        // bUnit's default WaitForAssertion budget is ONE SECOND — measured off the assembly, not
        // recalled: BunitContext.DefaultWaitTimeout == 00:00:01. Fifty test files call WaitForAssertion
        // and none passes a timeout of its own, so the entire component suite waits one second for a
        // render on a machine that may be starting Postgres containers alongside it.
        //
        // That is the whole story behind a day of FeedPageTests failures that reproduced on one build
        // node, never on an idle one, and never locally: a time budget is a canary for CPU contention,
        // and it fails in whichever class happens to be waiting — never the one responsible.
        //
        // Raising it cannot hide a regression, and that asymmetry is the point: a timeout produces only
        // FALSE FAILURES, never a false pass. A genuinely broken component does not start passing with a
        // larger budget — it never passes. This is unlike a retry, which does hide real intermittent
        // faults. Verified with Zenbook that nothing depends on a wait failing FAST: no
        // Assert.Throws<WaitForFailedException>, no catch around a WaitForAssertion, zero occurrences.
        DefaultWaitTimeout = TimeSpan.FromSeconds(10);

        // #7459 (A6) — «Вхідні» hosts a live tab (LiveComponentBase) that reads IConversationsClient. Every page that renders the
        // inbox needs both, and a page test that does not care about conversations should get an empty inbox, not a missing
        // service. A test that does care registers its own after this (last registration wins).
        var liveBroker = new FlowOS.Web.LiveSignals.LiveSignalBroker(Microsoft.Extensions.Logging.Abstractions.NullLogger<FlowOS.Web.LiveSignals.LiveSignalBroker>.Instance);
        LiveBroker = liveBroker;
        Services.AddSingleton(StudentNotes);
        Services.AddSingleton(new FlowOS.Web.Public.PrerenderHandoff<FlowOS.Web.Scheduling.StudioHomeSnapshot>(TimeProvider.System));
        Services.AddSingleton(new FlowOS.Web.Public.PrerenderHandoff<FlowOS.Web.Public.DirectorySnapshot>(TimeProvider.System));
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioHomeBeneathCache(TimeProvider.System));
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.LiveSignals.ILiveSignals>(liveBroker);
        Services.AddSingleton(new FlowOS.Web.LiveSignals.CircuitLiveSignals(
            liveBroker,
            new NoSignedInUser(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<FlowOS.Web.LiveSignals.CircuitLiveSignals>.Instance));
        Services.AddSingleton<FlowOS.Web.Conversations.IConversationsClient>(new EmptyConversationsClient());
        Services.AddSingleton<FlowOS.Web.Conversations.ITeamChatClient>(new FakeTeamChatClient());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.DeveloperPlatform.IStudioAppsClient>());
        Services.AddSingleton<FlowOS.Web.Conversations.ITeamChatSettingsClient>(new FakeTeamChatSettingsClient());

        // #7317 — a page behind a release flag reads the gate; the default in every test is the production default: OFF. A test of the dark path registers its own after this.
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OffReleaseFlagGate());
        // #13771 — the question after a booking: nothing is missing unless a test says so.
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Booking.IAfterBookingClient>());
        Services.AddSingleton<FlowOS.Web.Account.ISignInProviderAvailability>(new FakeSignInProviderAvailability());
        Services.AddSingleton<FlowOS.Web.Feed.ICalendarNearbyClient>(new NoNearbyClasses());
        // #11827 — the host registers the request seam per scope; a test has one scope, with no request until it calls AttachRequest.
        Services.AddSingleton<FlowOS.Web.PlatformServices.HttpRequestContext>();
        Services.AddSingleton<FlowOS.Web.PlatformServices.IRequestContext>(sp => sp.GetRequiredService<FlowOS.Web.PlatformServices.HttpRequestContext>());
        Services.AddSingleton<FlowOS.Web.PlatformServices.IClientStorage>(sp => sp.GetRequiredService<FlowOS.Web.PlatformServices.HttpRequestContext>());
        Services.TryAddScoped<FlowOS.Web.Drafts.IDraftStore, FlowOS.Web.Drafts.DraftStore>();
        // #13678 — no class has just ended in a fresh test.
        Services.TryAddScoped<FlowOS.Web.Feed.IWaiterHintClient>(_ => new NoWaiterHint());
        Services.TryAddScoped<FlowOS.Web.Feed.INextClassReader>(_ => new NoNextClass());
        Services.TryAddScoped<FlowOS.Web.Feed.INextClassClient>(_ => new NoNextClassOffer());
        Services.TryAddScoped<FlowOS.Web.Relationships.ISeriesDatesClient>(_ => new EmptySeriesDatesClient());
        // #10379 — the premises wizard reads the outage queues of the typed city's region: by default no city resolves and no schedule is held, so the row is never drawn.
        Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>(new NoCities());
        // #10476 — the catalogue pages and the space's line look for the guide of a district: by default there is none.
        Services.AddSingleton<FlowOS.Web.Guides.IGuideCatalogue>(new NoGuides());
        Services.AddSingleton(new FlowOS.Modules.Integrations.Application.PowerSchedule.PowerOutageWindowReader(new NoSchedules(), TimeProvider.System));
        // #10378 — the block «Тривога» of the integrations settings: no space view by default, so the row is never drawn.
        Services.AddSingleton<FlowOS.Web.Integrations.ISpaceAlarmSourceClient>(new FakeSpaceAlarmSourceClient());

        // #7360 — «Зали» in the studio cell reads this; the default is a space with no halls, so no switch appears. A test of the halls registers its own after this.
        Services.AddSingleton<FlowOS.Web.Leasing.ISpaceHallsClient>(new FakeSpaceHallsClient());
        // DEC-257: the settings tree asks whether the person owns the space (an administrator is not shown the tariff and the providers); by default they do, a test of the administrator replaces it.
        Services.AddSingleton<FlowOS.Web.Security.ISpaceOwnerGuard>(new FakeSpaceOwnerGuard(true));
        Services.AddSingleton<FlowOS.Web.Leasing.IRentalTermsClient>(new PremisesWizardHostTests.FakeRentalTermsClient());
        Services.AddSingleton<FlowOS.Web.Leasing.IHallRentClient>(new FakeHallRentClient());

        // #7373 — the wizard host reads the weekly online limit and keeps what was typed across «Активувати Pro»; the default answer is a Pro owner. A test of the limit registers its own after this.
        Services.AddSingleton<FlowOS.Web.Scheduling.IOnlineWeekQuotaClient>(new FakeOnlineWeekQuotaClient());
        Services.AddSingleton<FlowOS.Web.Leasing.IHallBusyClient>(new FakeHallBusyClient());
        // Meta v2 L1 (#10243): /p/{slug} reads a teacher's confirmed Instagram; by default nobody has one. A test about it registers its own.
        Services.AddSingleton<FlowOS.Web.Messenger.IPractitionerInstagramClient>(new NoInstagramClient());
        // Zoom Z1 (#10373): the settings page and the wizard page ask whether Zoom is on; by default the flag is off and nobody is connected. A test about Zoom registers its own.
        Services.AddSingleton<FlowOS.Web.Integrations.IZoomClient>(new FakeZoomClient());
        Services.AddSingleton<FlowOS.Web.Integrations.IAdsConversionsClient>(new FakeAdsConversionsClient());
        Services.AddSingleton<FlowOS.Web.Integrations.IAdPrivacyClient>(new FakeAdPrivacyClient());
        Services.AddScoped<FlowOS.Web.Integrations.AdPrivacyDoor>();
        Services.AddSingleton<FlowOS.Web.Integrations.IAdPermissionsClient>(new FakeAdPermissionsClient());
        Services.AddSingleton<FlowOS.Web.Integrations.IAdConversions>(AdConversions);
        Services.AddScoped<FlowOS.Web.Scheduling.EventWizardSession>();

        // FlowOS#4104 — DisciplineMultiSelect calls this on every render (indeterminate has no HTML
        // attribute, §2's tri-state rule). bUnit's JSInterop defaults to Strict, so any of the many
        // settings/onboarding pages that now render it would fail on DI-adjacent grounds unrelated to
        // what they assert, the same class of failure StudioTime below exists to prevent.
        JSInterop.SetupVoid("flowosSetIndeterminate", _ => true);
        JSInterop.SetupVoid("flowSegmentedPlace", _ => true).SetVoidResult();

        // #10923 — the catalogue's city chips read and remember the guest's last city in the browser's storage; nothing stored here.
        JSInterop.Setup<string?>("flowosVisitorCityGet").SetResult(null);
        JSInterop.SetupVoid("flowosVisitorCitySet", _ => true).SetVoidResult();
        Services.AddSingleton<Microsoft.AspNetCore.Http.IHttpContextAccessor>(new Microsoft.AspNetCore.Http.HttpContextAccessor());
        Services.AddScoped<FlowOS.Web.Geo.VisitorCityHint>();
        Services.AddScoped<FlowOS.Web.Geo.IViewerProfileCityClient>(_ => new NoProfileCityClient());

        // #4770 — FlowRing imports js/flow-ring.js for its swipe/wheel ratchet (§6a-gesture). The ring is
        // the shared primitive behind the Стрічка feed bar AND every settings surface, so it renders in a
        // large share of this suite; with Strict JSInterop each of those classes would fail on the import
        // rather than on what it asserts. Registered here for exactly the reason flowosSetIndeterminate
        // above is — a shared component's interop is not each caller's problem to declare. A class that
        // wants to ASSERT on the gesture wiring sets up its own module handle (last registration wins).
        var flowRing = JSInterop.SetupModule($"./js/flow-ring.js?v={FlowOS.Web.AssetVersion.Current}");
        flowRing.SetupVoid("attach", _ => true).SetVoidResult();
        flowRing.SetupVoid("detach", _ => true).SetVoidResult();

        // #8762 — FlowSwipeRow imports js/flow-swipe-row.js for the drag of a row's keys; a page that carries swipe rows (the inbox) renders in this suite without asserting on it.
        var swipeRow = JSInterop.SetupModule($"./js/flow-swipe-row.js?v={FlowOS.Web.AssetVersion.Current}");
        swipeRow.SetupVoid("attach", _ => true).SetVoidResult();
        swipeRow.SetupVoid("detach", _ => true).SetVoidResult();

        // TS-001 — OptionPicker imports js/opt-overflow.js for its Inline mode's chip-overflow probe
        // (component-canon §0a). Same reasoning as flow-ring.js above: registered once here rather than
        // per test class, since OptionPicker is the choice-control primitive and renders across most of
        // this suite (FlowSelect retired, #5848 migrated its last call site).
        var optOverflow = JSInterop.SetupModule($"./js/opt-overflow.js?v={FlowOS.Web.AssetVersion.Current}");
        optOverflow.SetupVoid("observe", _ => true).SetVoidResult();
        optOverflow.SetupVoid("unobserve", _ => true).SetVoidResult();

        // D52-K6f (#9923) — SheetListFrame imports js/slf-face.js to report its host's height to the pinned head; every list sheet renders it without asserting on it.
        var slfFace = JSInterop.SetupModule($"./js/slf-face.js?v={FlowOS.Web.AssetVersion.Current}");
        slfFace.SetupVoid("attach", _ => true).SetVoidResult();
        slfFace.SetupVoid("detach", _ => true).SetVoidResult();

        // #7658 — OptionPicker's Sheet mode imports js/option-popover.js to ask phone-or-desktop and to guard keys.
        // Loose, so isDesktop answers false and every existing test keeps the sheet path; a class that asserts on the
        // popover sets up its own handle (last registration wins), as the flow-ring note above says.
        JSInterop.SetupModule($"./js/option-popover.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;

        // #6835 — FlowKeyRowToggle starts the key-row overflow measurement from its first render
        // (component-canon §3b). Registered here for the same reason as opt-overflow.js: the public
        // profile and studio pages that carry a social row render across this suite.
        var keyRowFit = JSInterop.SetupModule($"./js/key-row-fit.js?v={FlowOS.Web.AssetVersion.Current}");
        keyRowFit.SetupVoid("observe", _ => true).SetVoidResult();
        keyRowFit.SetupVoid("unobserve", _ => true).SetVoidResult();

        // flowosDialog (dialog.js) — a plain global <script>, not an ES module, so it is a top-level
        // JSInterop setup rather than a module handle. OptionPicker's Sheet mode calls show/close on it.
        JSInterop.SetupVoid("flowosDialog.show", _ => true);
        JSInterop.SetupVoid("flowosDialog.close", _ => true);
        JSInterop.SetupVoid("flowosDialog.focus", _ => true);

        // #6132 — EventDetail imports js/event-detail-step-scroll.js the first time it opens a
        // Booking/Cancel/Pay/AddParticipant/Reschedule/Conduct step, to bring that step into view on a
        // class whose hero photo/description alone push it below the fold. EventDetail is exercised by
        // most of the booking-flow suite, same reasoning as flow-ring/opt-overflow above.
        var stepScroll = JSInterop.SetupModule($"./js/event-detail-step-scroll.js?v={FlowOS.Web.AssetVersion.Current}");
        stepScroll.SetupVoid("bringIntoView", _ => true);
        stepScroll.SetupVoid("activate", _ => true);

        // #6140/#6172 — FeedPage imports js/feed-prefs.js on every first render to read the persisted
        // period scope, so every one of the ~10 FeedPage* test classes would fail on the import under
        // Strict JSInterop rather than on what each asserts — same reasoning as flow-ring.js/opt-overflow.js
        // above. Default «All» (every row, past included); a test asserting a narrower period sets up its
        // own module handle (last registration wins).
        var feedPrefs = JSInterop.SetupModule($"./js/feed-prefs.js?v={FlowOS.Web.AssetVersion.Current}");
        feedPrefs.Setup<Dictionary<string, string>>("getPeriods").SetResult([]);
        feedPrefs.SetupVoid("setPeriod", _ => true).SetVoidResult();

        // #7540 — TenantUnavailablePage resolves the suspended space's name and display reason; a page that renders
        // for no suspended space says nothing of one, which is what the default answers.
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Account.ISuspendedSpaceClient>());

        Services.AddAuthorization(options =>
        {
            options.AddPolicy(AuthorizationPolicies.StudioStaff, p => p.RequireAuthenticatedUser());
            // The wizard's organiser row asks the Practitioner policy; an unregistered policy THROWS in
            // the framework's evaluator, which would fail every create-form test that mounts it.
            options.AddPolicy(AuthorizationPolicies.Practitioner, p => p.RequireAuthenticatedUser());
        });

        // #3058 — FlowCard and FeedPage now resolve StudioTime to render a slot's hour, and FlowCard is
        // rendered by a large share of this suite: without the registration every one of those tests fails
        // on DI rather than on anything it asserts. Built from empty configuration on purpose, so tests
        // exercise the same Europe/Kyiv default the app falls back to.
        //
        // #8330 — and its clock stands at the START of the studio day, not at the wall clock. The calendar's «Майбутні» hides what has already
        // ended against this clock, and the fixtures are anchored on today (MakeItem at 10:00Z): on the wall clock every one of them goes stale
        // at some hour and the suite is red from then to midnight, every day. A test that is about "past" or "now" pins the clock itself (PinClock).
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(
            new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new StartOfStudioDayClock()));


        // #3518 — StudioClassesPage injects IConfiguration to read the platform Maps browser key
        // (GoogleMaps:BrowserApiKey). Built empty by default, same posture as StudioTime above: most
        // tests get the real "no key configured" omission path; a test exercising the map registers its
        // own IConfiguration with the key set (last registration wins).
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        // #7293 — pages build their absolute public links from this; the real one is registered in Program.cs.
        Services.AddSingleton<FlowOS.Web.Presentation.IPublicOrigin, FlowOS.Web.Presentation.PublicOriginProvider>();
        // #8450 — VerifyEmailPage opens the address the confirm endpoint sealed; the real provider is registered by Identity.
        Services.AddSingleton<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());

        // #5976 — SignInPage words an operator's lock with the support contact /contacts publishes, through
        // this resolver. Default: no merchant data and no origin configured, i.e. the «Contacts page» fallback
        // sentence; a test about the contact itself registers its own options (last registration wins).
        Services.AddOptions();
        Services.Configure<FlowOS.Web.Pricing.PricingCatalogueOptions>(_ => { });
        // #6975 — LandingLayout now renders the public footer, which reads these two: the acquirer
        // trust-mark (BillingOptions) and the social word-marks (SocialLinks). Default/empty is fine —
        // the LiqPay mark renders nothing off a null provider and the social cluster renders no links.
        Services.Configure<FlowOS.Modules.Platform.Infrastructure.Billing.PlatformBillingOptions>(_ => { });
        Services.Configure<FlowOS.Web.Platform.PublicSocialLinksOptions>(_ => { });
        Services.AddSingleton<FlowOS.Web.Presentation.IPublicChromeSettings, FlowOS.Web.Platform.PublicChromeSettingsProvider>();
        Services.AddSingleton<FlowOS.Web.Platform.SupportContactResolver>();

        // #4518 — StudioClassesPage also injects the probe that catches a configured-but-refused key.
        // Default: always usable, so every existing map test (which is about the key+address presence
        // guard, not the probe) keeps rendering the iframe unchanged; a test about the probe itself
        // registers a fake that reports refused (last registration wins).
        Services.AddSingleton<FlowOS.Web.Maps.IGoogleMapsEmbedKeyProbe>(new AlwaysUsableGoogleMapsEmbedKeyProbe());

        // #7060 — StudioSettingsBody's map pin reverse-geocodes a picked point through the Photon provider
        // (the same one the venue-less event form injects). Registered here so every test that renders the
        // body activates it; this one answers 503 — ReverseAsync maps a non-success to null, the «no address
        // found» path — and a test about the pick registers its own with a canned answer (last wins).
        Services.AddSingleton(new FlowOS.Web.Geo.PhotonGeoSuggestionProvider(
            new HttpClient(new UnavailableGeoHandler()),
            new FlowOS.Web.Geo.GeoSuggestionCache(),
            new ConfigurationBuilder().Build(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<FlowOS.Web.Geo.PhotonGeoSuggestionProvider>.Instance));

        Services.RemoveAll<IAuthorizationService>();
        Services.AddSingleton<IAuthorizationService, AllowAuthorizationService>();

        // FlowDock/EventDetail/RolesSettingsBody resolve role-gating through the shared primitive
        // (#2741) instead of raw IsInRole. Wraps the always-succeeds stub above — tests that need to
        // exercise a real deny/allow split (e.g. ClientPermissionCheckTests) build their own
        // IAuthorizationService against real policies rather than relying on this component-test stub.
        Services.AddSingleton(_viewAs);
        Services.AddScoped<IClientPermissionCheck>(sp => sp.GetRequiredService<ViewAsHolder>().Facet is { } held
            ? new HoldsOnlyFacetPermissionCheck(held)
            : new ClientPermissionCheck(sp.GetRequiredService<IAuthorizationService>()));

        // #3553 — /platform/legal's two pages resolve the platform-admin question through its own named
        // primitive (PlatformAdmin is authorization, not a facet). Wraps the stub above, so it allows by
        // default here; a test exercising the denied state registers its own.
        Services.AddScoped<IPlatformAdminGate, PlatformAdminGate>();

        // Mirror the app's cross-cutting localization DI so any component/layout that embeds a
        // localized control (e.g. FlowLanguageSwitcher in the header) renders under bUnit.
        Services.AddLogging();
        Services.AddLocalization(options => options.ResourcesPath = "Resources");

        // #4016 — FlowAvatar injects the nebula render cache. One instance per BunitContext, i.e. per test,
        // so a test that asserts on Hits/Misses reads only its own renders and never a sibling test's.
        Services.AddSingleton<FlowOS.Web.Components.Shared.Nebula.FlowAvatarNebulaCache>();

        // #3331 — PractitionerPublicProfilePage (and other discipline-display surfaces) inject
        // IDisciplineTaxonomyReader to resolve the localised display name; register a fake so those
        // components render without the real Practitioner.Infrastructure JSON-file singleton.
        Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Taxonomy.IDisciplineTaxonomyReader>(
            new FakeDisciplineTaxonomyReader());

        // #10828 layer 6c — the teacher's disciplines page is the board alone now (the flag and the flat body are gone), so every page test that opens it needs the detail client.
        Services.TryAddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IPractitionerDisciplineDetailClient>());

        // DiscoverPage and FlowFeed inject IActiveFeedStore; register a no-op stub so
        // components render without requiring the real StudentFeedSource → IStudentClient chain.
        Services.AddScoped<IActiveFeedStore, NullActiveFeedStore>();

        // #2570 — the settings body now asks WHERE a notification would go before asking which ones you
        // want. In a component test nobody has connected Telegram, and the studio has no bot.
        Services.AddScoped<FlowOS.Web.Telegram.ITelegramConnectClient, NullTelegramConnectClient>();
        Services.AddScoped<FlowOS.Web.Scheduling.ISpaceMembershipCoverageClient, NullSpaceMembershipCoverageClient>();

        // #3708 — the second delivery row, same default-unavailable shape as Telegram above: no studio
        // Page connected in a component test.
        Services.AddScoped<FlowOS.Web.Messenger.IMessengerConnectClient, NullMessengerConnectClient>();

        // #7121 — the person's own Messenger block is hidden until the operator configures the platform Page, which
        // nothing does in a component test: both surfaces report «not available».
        Services.AddScoped<FlowOS.Web.Messenger.IPlatformMessengerConnectClient, NullPlatformMessengerConnectClient>();

        // #4823 — SecuritySettingsBody asks whether a phone can be verified at all before offering to.
        // Same default-unavailable shape as the two rows above: no platform bot is configured in a
        // component test, which is also the state of every stand until an operator sets a token.
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient, NullPlatformTelegramVerificationClient>();
        // #12190 — a reader that knows no account; a test that needs one registers its own.
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Account.IAccountIdentityReader>());

        // FeedPage injects IPractitionerScheduleClient for the «Простори» claim action (#2322); register
        // a no-op stub so any test rendering FeedPage doesn't need the full Scheduling client chain.
        Services.AddScoped<IPractitionerScheduleClient, NullPractitionerScheduleClient>();
        // #4087 — PractitionerPublicProfilePage injects both for its Sessions/Where-I-teach lists.
        // Empty defaults, matching the rest of this file's convention: a test that means to show
        // sessions/studios registers its own fake deliberately.
        Services.AddScoped<IPublicScheduleClient, NullPublicScheduleClient>();
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Memberships.IMembershipPurchaseClient>());
        // #6957 — CreateSlotPage reads the studio's default format/link on a create. Default: none stored, so the
        // form opens as it always did — a test about the pre-fill registers its own fake.
        Services.AddScoped<FlowOS.Web.Scheduling.IClassDefaultsClient, NullClassDefaultsClient>();
        // #12216 — the «Тариф» body reads the shop's product count. Default: no reading (the limits are off).
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Shop.IShopAdminClient>());
        // #7249 — IntegrationsSettingsBody renders the «Віджет запису» group. Default: a studio that is not on
        // Pro, so the group is its one locked row — a test about the group registers its own fake.
        Services.AddScoped<FlowOS.Web.Booking.IBookingWidgetSettingsClient, NullBookingWidgetSettingsClient>();
        // #7380 — IntegrationsSettingsBody renders the «Посилання для соцмереж» group. Default: a studio with no slug.
        Services.AddScoped<FlowOS.Web.Booking.IStudioPublicLinkClient, NullStudioPublicLinkClient>();
        Services.AddScoped<ICollaborationClient, NullCollaborationClient>();
        // #4953 — StudentDetail injects this for its «Прибрати» dock key. Default: EstablishAsync/
        // SeverAsync no-op, GetStudentsAsync empty — a test about Sever itself registers its own fake
        // (matching the rest of this file's convention).
        Services.AddScoped<FlowOS.Web.Relationships.ITeacherStudentEdgeClient, NullTeacherStudentEdgeClient>();
        // #6547 — StudentDetail injects this for its auto-loaded «Заняття разом» region. Default: no
        // shared history for anyone, matching the rest of this file's convention — a test about the
        // region itself registers its own fake.
        Services.AddScoped<FlowOS.Web.Booking.IStudentBookingClient, NullStudentBookingClient>();
        Services.AddScoped<FlowOS.Web.Booking.IInstallPromptSignals, NeverBookedInstallPromptSignals>();
        Services.AddScoped<FlowOS.Web.Notifications.IEventSoundQuietHours, NeverQuietEventSoundQuietHours>();
        Services.AddScoped<FlowOS.Web.Offline.IOfflineSnapshotStore, NullOfflineSnapshotStore>();
        Services.AddScoped<FlowOS.Web.Relationships.ISessionInterestClient, NullSessionInterestClient>();
        // #6779 — PractitionerDetail injects this for its «Порадити» step. Default: the viewer follows no studio and has sent
        // nothing, so the key is absent — a test about the step registers its own fake.
        Services.AddScoped<FlowOS.Web.Relationships.ICollaborationRecommendationClient, NullCollaborationRecommendationClient>();
        // #6592 — StudentDetail injects both for its «Записати на план» step. Defaults are inert doubles: the step
        // only calls them once opened, and a test about the step registers its own (last registration wins).
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.LearningPaths.ILearningPathClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.LearningPaths.IEnrollmentClient>());
        // The host answers it with the same client (HostWebExtensions), so a test that registers its own ILearningPathClient is read here too.
        Services.AddTransient<FlowOS.Web.LearningPaths.IPlanStepsReader>(sp => sp.GetRequiredService<FlowOS.Web.LearningPaths.ILearningPathClient>());
        // #6954 — the settings catalogue bodies (ContentPagesSettingsBody) inject the content clients; inert
        // doubles so SettingsPage renders either page category without a test configuring them. A test about a
        // body registers its own (last registration wins).
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.ContentHub.IContentAdminClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.ContentHub.IPlatformContentAdminClient>());

        // FeedPage injects IPractitionerClient (#6645: the empty «Учні» offers the teacher's own /p/{slug});
        // an unconfigured substitute returns a null profile, i.e. "no profile → plain empty message". A test
        // needing a real profile registers its own after base setup (last registration wins).
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IPractitionerClient>());
        // D52-V2a (#9982): SettingsPage reads the teacher's visibility; an unconfigured substitute answers «none» — no row. A test about the row registers its own.
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Practitioner.ITeacherVisibilityClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Profile.IStudentProfileChecklistClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Profile.IProfileReminderClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Payments.IOnlinePaymentLimitReminderClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Billing.IProCardMissingRowClient>());
        // #13219 — no membership is about to end unless a test says so.
        var memberships = NSubstitute.Substitute.For<FlowOS.Web.Memberships.IStudentMembershipsClient>();
        NSubstitute.SubstituteExtensions.ReturnsForAnyArgs(memberships.GetMineAsync(default, default), System.Threading.Tasks.Task.FromResult<System.Collections.Generic.IReadOnlyList<FlowOS.Web.Memberships.StudentMembershipView>>([]));
        Services.AddSingleton(memberships);
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Settings.ISpaceSettingsFactsClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Settings.ITeacherSettingsFactsClient>());
        // LauncherSheet's tiles read their facts (today's class, the next one, plans, rent) through IMenuFactsReader; an empty answer is the default, a test about a tile replaces it.
        var menuFacts = NSubstitute.Substitute.For<FlowOS.Web.Feed.IMenuFactsReader>();
        NSubstitute.SubstituteExtensions.ReturnsForAnyArgs(menuFacts.ReadAsync(default, default, default, default), Task.FromResult(FlowOS.Web.Feed.MenuFacts.Empty));
        Services.AddSingleton(menuFacts);
        // «Ведучі» reads the invitations its space sent and searches the teachers to invite through ILeaderInviteClient; an empty answer is the default, a test about the invitation replaces it.
        var leaderInvites = NSubstitute.Substitute.For<FlowOS.Web.Practitioner.ILeaderInviteClient>();
        NSubstitute.SubstituteExtensions.ReturnsForAnyArgs(leaderInvites.GetInvitedAsync(default, default), Task.FromResult<IReadOnlyList<FlowOS.Web.Practitioner.TeacherInviteRow>>([]));
        NSubstitute.SubstituteExtensions.ReturnsForAnyArgs(leaderInvites.SearchAsync(default, default, default), Task.FromResult<IReadOnlyList<FlowOS.Web.Practitioner.TeacherInviteRow>>([]));
        NSubstitute.SubstituteExtensions.ReturnsForAnyArgs(leaderInvites.GetRequestsAsync(default, default), Task.FromResult<IReadOnlyList<FlowOS.Web.Practitioner.TeacherInviteRow>>([]));
        Services.AddSingleton(leaderInvites);
        // #8497 — BecomeTeacherSheet's address check; a test about the sheet registers its own answers (last registration wins).
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Practitioner.ITeacherActivationClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Scheduling.IHostingRequestClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Scheduling.ISubstitutionClient>());
        // The unified settings page (#6951) resolves ALL THREE facets' hard gates, so it injects all three gate
        // states and both clients. They are scoped per circuit in the app; a test that needs a specific client
        // registers its own after this and wins.
        Services.AddScoped<FlowOS.Web.Admin.AdminDisciplineGateState>();
        Services.AddScoped<FlowOS.Web.Practitioner.PractitionerGateState>();
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Student.IStudentClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Student.IAccountContactClient>());
        // #10828 layer 7f-3b — the event wizard books the person who asked for a session; a test that publishes one replaces this.
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Booking.IVenuelessBookingClient>());
        // DEC-391: no student profile by default — «Безпека» then draws no «Показувати викладачам» switch; a test that needs one registers its own.
        var sharing = NSubstitute.Substitute.For<FlowOS.Web.Student.IContactSharingClient>();
        NSubstitute.SubstituteExtensions.Returns(
            sharing.GetAsync(NSubstitute.Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), NSubstitute.Arg.Any<CancellationToken>()),
            Task.FromResult(new FlowOS.Web.Student.ContactSharingDto(false, false, false)));
        Services.AddSingleton(sharing);
        // D52-V3: nobody has asked anyone for contacts by default (state None); a test that needs a request registers its own.
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Relationships.IContactAskClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Relationships.IContactAskAnswerClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Relationships.IContactOfferClient>());
        // D52-V2: no «хто побачить ваш телефон» line by default; a test that needs one registers its own.
        var bookingContact = NSubstitute.Substitute.For<FlowOS.Web.Student.IBookingContactClient>();
        NSubstitute.SubstituteExtensions.Returns(
            bookingContact.GetAsync(NSubstitute.Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), NSubstitute.Arg.Any<string?>(), NSubstitute.Arg.Any<string?>(), NSubstitute.Arg.Any<CancellationToken>()),
            Task.FromResult(FlowOS.Web.Student.BookingContactLine.None));
        Services.AddSingleton(bookingContact);
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Admin.IStudioSettingsClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Components.Shared.ICoverFocusClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Admin.IGoogleBusinessImportClient>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IGoogleMeetClient>());
        Services.AddSingleton<FlowOS.Web.Scheduling.PendingSlotId>();
        // #7362 — FeedPage reads the space's alarm rule for the host's banner; a test with no alarm never asks, one that does sets it.
        var spaceAlarm = NSubstitute.Substitute.For<FlowOS.Web.Scheduling.ISpaceAlarmClient>();
        NSubstitute.SubstituteExtensions.Returns(spaceAlarm.GetAsync(NSubstitute.Arg.Any<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>(), NSubstitute.Arg.Any<CancellationToken>()),
            Task.FromResult(new FlowOS.Web.Scheduling.SpaceAlarmFacts(null, null, "вул. Сагайдачного, 12")));
        Services.AddSingleton(spaceAlarm);
        // #10828 — EventDetail asks it for «Пауза» / «Відновити» of the host's class (moved from SlotDetail).
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Scheduling.IScheduleAdminClient>());
        // #10378 — the yellow line of an alarm nearby: no space has one by default.
        var alarmNear = NSubstitute.Substitute.For<FlowOS.Web.Scheduling.ISpaceAlarmNearClient>();
        NSubstitute.SubstituteExtensions.Returns(alarmNear.ReadAsync(NSubstitute.Arg.Any<IReadOnlyCollection<Guid>>(), NSubstitute.Arg.Any<CancellationToken>()),
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>()));
        Services.AddSingleton(alarmNear);
        // #4468 — PractitionerDetail's invite-time picker injects this to load the roster's unlinked
        // placeholders. Default: empty roster, matching the rest of this file's convention — a test
        // about the picker itself registers its own fake.
        Services.AddScoped<IStudioInstructorClient, NullStudioInstructorClient>();
        // #13737 — a leader's page reads through this; by default no leader is found.
        Services.AddScoped(_ => NSubstitute.Substitute.For<ILeaderCardClient>());
        // #12156 — «Попит» injects the space's client for its requests for a teacher, read only behind Release.Relationships.SeekTeacher; a test about it registers its own fake.
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Relationships.ISpaceTeacherSeekClient>());
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IInstructorInvitationClient>());
        // #3111 — EventDetail injects this, and EventDetail renders in many suites. A default that
        // REFUSES (null = no standing) is the safe one: a test that means to show the step registers its
        // own fake deliberately, rather than the step appearing everywhere by default.
        Services.AddScoped<FlowOS.Web.Scheduling.ISignUpListClient, NullSignUpListClient>();
        // #6364 — EventDetail asks this once a class has ended. Default: no sealed record (null), so every
        // suite keeps the ordinary past state; a test about «Присутні» registers its own fake.
        Services.AddScoped<FlowOS.Web.Profile.IPastClassClient, NullPastClassClient>();

        // FeedPage injects IHostPaymentClient for the «Оплати» Accept/Record sheets (#2326); register
        // a no-op stub so any test rendering FeedPage doesn't need the full Payments client chain.
        Services.AddScoped<IHostPaymentClient, NullHostPaymentClient>();

        // FeedPage reads the number of membership kinds for the foot row of the «Абонементи» cell (D52-M3); a test that cares registers its own after this.
        Services.TryAddSingleton(_ => NSubstitute.Substitute.For<FlowOS.Web.Memberships.IMembershipAdminClient>());
        Services.TryAddSingleton(_ => NSubstitute.Substitute.For<FlowOS.Web.Memberships.IMembershipSaleClient>());
        Services.TryAddSingleton(_ => NSubstitute.Substitute.For<FlowOS.Web.Memberships.IMembershipUsageClient>());

        // MainLayout injects IPersonalNotificationsClient for the unread badge (#1964); register a
        // no-op stub so any test that renders MainLayout doesn't require the full notifications stack.
        Services.AddScoped<IPersonalNotificationsClient, NullPersonalNotificationsClient>();
        // #7311 — «Потребує дії» at the top of Актуальне reads through this; a test that wants rows registers its own.
        Services.AddScoped<FlowOS.Web.Notifications.ActionItems.IActionItemsClient, NullActionItemsClient>();
        // #8142 — the sums behind a class row's money lines; a test that wants lines registers its own.
        Services.AddScoped<FlowOS.Web.Notifications.ActionItems.IClassMoneyClient, NullClassMoneyClient>();
        Services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        // #9976 4d — the links into the class catalogue: none unless a test says so, so no page draws a «Ще йога у Києві» line.
        Services.TryAddSingleton<FlowOS.Web.Leasing.ISpaceHallSeekClient>(new FakeSpaceHallSeekClient());
        Services.TryAddScoped<FlowOS.Web.ClassCatalogue.IClassCatalogueLinks, NullClassCatalogueLinks>();
        // #10318 — the block «Інші викладачі напряму …» and the held-class line of /p: none unless a test says so.
        Services.TryAddScoped<FlowOS.Web.ClassCatalogue.IClassCataloguePeers, NullClassCataloguePeers>();
        Services.TryAddScoped<FlowOS.Web.Practitioner.IConductedClassesClient, NullConductedClassesClient>();
        // #13988 — the page of a teacher is composed by the real reader from the clients a test registers.
        Services.TryAddScoped<FlowOS.Web.Public.TeacherPageReader>();
        // #12528 — the published learning plans of /p and /s: none unless a test says so, so no page draws a «Плани» key.
        Services.TryAddScoped<FlowOS.Web.LearningPaths.IPlanStartClient, NullPlanStartClient>();
        Services.TryAddScoped<FlowOS.Web.Memberships.ITeacherGiftClient, NullTeacherGiftClient>();
        Services.TryAddScoped<FlowOS.Web.Memberships.ITeacherGiftOfferClient, FlowOS.Web.Memberships.TeacherGiftOfferClient>();
        Services.TryAddScoped<FlowOS.Web.Memberships.ITeacherGiftSalesClient, NullTeacherGiftSalesClient>();
        // #8317 — «Із ваших занять» on the space's disciplines; no classes unless a test says so.
        Services.TryAddScoped<FlowOS.Web.Scheduling.ISpaceTaughtDisciplinesClient, NullSpaceTaughtDisciplinesClient>();
        // «Для кого» on /p (#9311) names the audiences through the catalogue; the real document, as in production.
        Services.TryAddSingleton<FlowOS.Web.Relationships.ISpaceLeadClient>(new FakeSpaceLeadClient());
        Services.TryAddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>(_ =>
            FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCatalogueReader.FromJson([File.ReadAllText(CatalogueDocument())]));
        // #6257 — the feed marks notifications read through this, and the bell listens on the signal.
        Services.AddScoped<NotificationReadSignal>();
        Services.AddScoped<FlowOS.Web.Shell.ShellAccountSignal>();
        Services.AddScoped<IFeedReadState, NullFeedReadState>();

        // #2907 — the inbox + «Сповіщення» feed cell resolve a notification's human label through this;
        // the real resolver only needs the localizers (already registered above), so use it as-is.
        Services.AddScoped<FlowOS.Web.Notifications.INotificationLabelResolver, FlowOS.Web.Notifications.NotificationLabelResolver>();
        // D52-E8 — the detail of an event in «Події» says its full text through the template registry, as the email and the push do.
        Services.AddScoped<FlowOS.Web.Notifications.IEmailTemplateResolver, FlowOS.Web.Notifications.EmailTemplateResolver>();
        Services.AddScoped<FlowOS.Web.Notifications.IMyEventRows, FlowOS.Web.Notifications.MyEventRows>();
        Services.AddScoped<FlowOS.Web.Notifications.ActionItems.INeedsActionRows, FlowOS.Web.Notifications.ActionItems.NeedsActionRows>();

        // #2876 — MainLayout injects the first-run nudge seeder. The real service is safe under test: it
        // opens its own scope and swallows a missing RequestNotificationHandler, so its EnsureAsync no-ops
        // rather than throwing when a test renders MainLayout without the full Notifications write chain.
        Services.AddScoped<FlowOS.Web.Notifications.FirstRunNudgeService>();

        // #7053 — MainLayout resolves the account trigger's photo; empty by default (no face -> the initial).
        Services.AddScoped<FlowOS.Web.Profile.IPersonAvatarClient>(_ => new FakePersonAvatarClient());

        // #6490 — MainLayout injects ISubscriptionBillingClient to resolve FlowAccountMenu's
        // «Розблокувати Pro» row. Default: GrantsPro true (the quiet state — no existing test starts
        // seeing a row it isn't about), same convention as every Null*/Always* default in this file; a
        // test about the row itself registers its own fake reporting GrantsPro false.
        Services.AddScoped<ISubscriptionBillingClient>(_ => new NullSubscriptionBillingClient());
        // The shell's narrow seams, as the host registers them: the real adapters over the doubles above, so a test that fakes a client still steers the shell.
        Services.AddScoped<FlowOS.Web.Shell.IShellAccountReader, FlowOS.Web.Shell.ShellAccountReader>();
        Services.AddScoped<FlowOS.Web.Shell.IShellUnreadClient, FlowOS.Web.Shell.ShellUnreadClient>();
        Services.AddScoped<FlowOS.Web.Shell.IShellBillingSignals, FlowOS.Web.Shell.ShellBillingSignals>();
        Services.AddScoped<FlowOS.Web.Shell.IShellHostSettings, FlowOS.Web.Shell.ShellHostSettings>();
        Services.AddScoped<FlowOS.Web.Shell.IFirstRunNudges>(sp => sp.GetRequiredService<FlowOS.Web.Notifications.FirstRunNudgeService>());

        // FeedPage injects INotificationsAdminClient for the «Сповіщення» send sheet (#2514); register a
        // no-op stub so any test rendering FeedPage doesn't need the full Notifications client chain.
        Services.AddScoped<FlowOS.Web.Notifications.INotificationsAdminClient, NullNotificationsAdminClient>();
        Services.AddScoped<FlowOS.Web.Notifications.IHiddenBannerClient, NullHiddenBannerClient>();
        Services.AddScoped<FlowOS.Web.Notifications.ICountdownClient, DefaultCountdownClient>();

        // FeedPage injects IWaitlistClient for the «Черга» join sheet (#2517); same reason.
        Services.AddScoped<FlowOS.Web.Booking.IWaitlistClient, NullWaitlistClient>();

        // FeedPage injects IStudentWaitlistClient for the «Вийти з черги» swipe (#8762 layer 9); a test that cares registers its own fake after this.
        Services.AddScoped<FlowOS.Web.Booking.IStudentWaitlistClient, NullStudentWaitlistClient>();

        // FeedPage injects ITrustLedgerClient for the «Довіра» cell's opt-in (#6948); a test that cares
        // about the ledger registers its own fake after this.
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Practitioner.ITrustLedgerClient>());

        // EventDetail injects IRescheduleClient for the «Перенести» step (#2847).
        Services.AddScoped<FlowOS.Web.Booking.IRescheduleClient, NullRescheduleClient>();

        // EventDetail injects IBookingAdminClient for the «Додати запис» pre-class add step (#6125).
        Services.AddScoped<FlowOS.Web.Booking.IBookingAdminClient, NullBookingAdminClient>();

        // EventDetail injects ICrmAdminClient for the «Додати гостя без даних» visitor door (#6365).
        Services.AddScoped<FlowOS.Web.CRM.ICrmAdminClient, NullCrmAdminClient>();
        // #8286 — the client card reads the person's attendance beside the card; a context that does not care gets none, which is a card without that row.
        Services.AddScoped<FlowOS.Web.CRM.IClientVisitsClient, NullClientVisitsClient>();
        Services.AddScoped<FlowOS.Web.CRM.IClientCardFactsClient, NullClientCardFactsClient>();
        Services.AddScoped<FlowOS.Web.CRM.IClientNoteAccess, AllowingClientNoteAccess>();

        // #2981 — CreateSlotPage injects IPaymentProviderConnectionsClient to decide whether a free class
        // should carry the "online prepay will not be offered" note. Registered HERE rather than in that
        // page's own test file: a new @inject on a rendered page breaks every test that renders it, and
        // the fix belongs where the next page to need it will also find it (the lesson of #2928).
        // Defaults are the quiet ones — no provider, policy Off — so no existing test starts seeing a note.
        Services.AddScoped<IPaymentProviderConnectionsClient, NullPaymentProviderConnectionsClient>();
        Services.AddSingleton<FakeTenantPaymentSettingsClient>();
        Services.AddScoped<FlowOS.Web.Payments.ITenantPaymentSettingsClient>(sp => sp.GetRequiredService<FakeTenantPaymentSettingsClient>());
        Services.AddSingleton<FakePractitionerPaymentRulesClient>();
        Services.AddScoped<FlowOS.Web.Payments.IPractitionerPaymentRulesClient>(sp => sp.GetRequiredService<FakePractitionerPaymentRulesClient>());

        // #5571 — CreateSlotPage now injects IHostLeaseClient to predict whether the slot it is about to
        // create will resolve to a leasing practitioner (DEC-094 rule 2) rather than the studio, so its
        // free-class/no-rail note asks the right owner's connections. Registered here for the same reason
        // the payments client above is: a new @inject on a rendered page breaks every existing test that
        // renders it. Default reports no leases at all, so every existing test keeps resolving to the
        // studio, exactly as before this fix — a test about a leasing practitioner registers its own fake.
        Services.AddScoped<FlowOS.Web.Leasing.IHostLeaseClient, NullHostLeaseClient>();

        // #6315 — HostLeaseDetail now reads the rent charges raised under a lease for its «use» block, so
        // any test that opens the sheet needs this resolved. Default: no charges, for any lease.
        Services.AddScoped<FlowOS.Web.Leasing.IRentChargeClient, NullRentChargeClient>();

        // #13161 — HostLeaseDetail asks whether the teacher's lease is a rental they can cancel. Default: none is.
        Services.AddScoped<FlowOS.Web.Leasing.ITeacherRentalCancelClient, NullTeacherRentalCancelClient>();

        // #4406 — PublicCalendarFeedSettingsBody is now a permanent child of StudioSettingsBody
        // (and wired into the practitioner ring), so any test rendering either needs this resolved,
        // not just tests specifically about the feed. Default: not enabled, mutations unsupported —
        // a test about the feed itself registers its own fake, same convention as the payments client.
        Services.AddScoped<FlowOS.Web.Feeds.IPublicCalendarFeedClient, NullPublicCalendarFeedClient>();

        // #2874 — PaymentsSettingsBody now injects IPaymentProviderRegistry for its enabled-provider list
        // (was a hardcoded array). Registered here for the same reason as the client above (#2981): a new
        // @inject on a rendered component must not break every test that renders it. The real registry over
        // an all-enabled flag set = the three providers the body used to hardcode, so behaviour is preserved.
        Services.AddSingleton<FlowOS.Modules.Payments.Application.Registry.IPaymentProviderRegistry>(
            new FlowOS.Modules.Payments.Application.Registry.PaymentProviderRegistry(new DefaultPaymentFeatureFlags()));

        // #3720 — the two storefront pages now list their published Content Hub pages, so they inject a
        // public content client. Registered here for the same reason as the two above: a new @inject on a
        // rendered page breaks every test that renders it. The default answers "nothing published", the
        // quiet state — the region renders nothing, so no existing test starts seeing a new section.
        Services.AddSingleton<FlowOS.Web.ContentHub.IPublicContentClient, NoPublishedPagesContentClient>();
        Services.AddSingleton<FlowOS.Web.ContentHub.IPublicPlatformContentClient, NoPublishedPagesPlatformContentClient>();

        // MainLayout injects ShellGateState (drives the dock hard-gate lock). Concrete, no deps.
        Services.AddScoped<FlowOS.Web.Components.ShellGateState>();
        // LauncherSheet reads the space's name once per circuit for the «Меню» board (Release.Shell.MenuBoard).
        Services.AddScoped<FlowOS.Web.Components.ShellSpaceNameState>();
        // FlowDock injects ShellDockState (drives the contextual dock). Concrete, no deps.
        Services.AddScoped<FlowOS.Web.Components.ShellDockState>();
        Services.AddScoped<FlowOS.Web.Components.ShellActionsState>();
        // #9893 (D52-H3) — the shell draws the «?» key and the help sheet; the real catalogue (embedded articles) and no pictures.
        Services.AddSingleton<FlowOS.Web.Help.IHelpCatalogue>(new FlowOS.Web.Help.EmbeddedHelpCatalogue(typeof(FlowOS.Web.Help.EmbeddedHelpCatalogue).Assembly));
        Services.AddSingleton<FlowOS.Web.Help.IHelpShotCatalogue>(new FlowOS.Web.Help.WebRootHelpShotCatalogue(new Microsoft.Extensions.FileProviders.NullFileProvider()));
        Services.AddScoped<FlowOS.Web.Help.HelpSheetState>();
        // #13702 — the mark key asks for the person's classes only with Release.Help.Choice on; a fresh test has none.
        Services.TryAddScoped<FlowOS.Web.Help.IHelpChoiceClient>(_ => new NoHelpChoice());
        Services.AddScoped<FlowOS.Web.Help.HelpChoiceState>();
        Services.AddScoped<FlowOS.Web.Relationships.ProposeSessionState>();
        // MainLayout mounts the «Запропонувати» sheet (#11658); it asks for the teachers only when opened.
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Relationships.IProposeSessionClient>());
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Scheduling.ISpaceRequestSender>());
        Services.AddScoped<FlowOS.Web.Components.LauncherMenuCache>();
        Services.AddScoped<FlowOS.Web.Feed.IMenuReader, FlowOS.Web.Feed.MenuReader>();
        Services.AddScoped<FlowOS.Web.Feed.IMenuSearch, FlowOS.Web.Feed.MenuSearchReader>();
        // #7752 — MainLayout mounts FlowNotices (the shell's polite region and its one toast).
        Services.AddScoped(sp => new FlowOS.Web.Components.ShellNotices(sp.GetService<TimeProvider>() ?? TimeProvider.System));
        Services.AddScoped<FlowOS.Web.PlatformServices.IPushAskDeviceState>(sp => new FlowOS.Web.Notifications.JsPushAskDeviceState(sp.GetRequiredService<Microsoft.JSInterop.IJSRuntime>()));
        Services.AddScoped(sp => new FlowOS.Web.Notifications.PushAskPrompt(sp.GetRequiredService<FlowOS.Web.PlatformServices.IPushAskDeviceState>(), sp.GetService<TimeProvider>() ?? TimeProvider.System));
        // net11 task 1.4 (#11828): the attribution and viewport probes pages ask instead of the JS runtime.
        Services.TryAddScoped<FlowOS.Web.PlatformServices.IAttributionReader>(sp => new FlowOS.Web.Account.AttributionInterop(sp.GetRequiredService<Microsoft.JSInterop.IJSRuntime>()));
        Services.TryAddScoped<FlowOS.Web.PlatformServices.IViewportProbe>(sp => new FlowOS.Web.Components.JsViewportProbe(sp.GetRequiredService<Microsoft.JSInterop.IJSRuntime>(), sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<FlowOS.Web.Components.JsViewportProbe>>()));
        Services.AddScoped<FlowOS.Web.Components.SheetHostState>();

        // Facet-scoped surfaces (feed, calendar, settings bodies, EventDetail) resolve their roles through
        // ActiveFacetRoles (#2762). Its one dep, the permission check, is already registered above, so this mirrors Program.cs.
        Services.AddScoped<FlowOS.Web.Components.ActiveFacetRoles>();

        // The launcher reads whether the viewer owns the space (#11878): an owner unless a test says otherwise.
        var spaceAccess = NSubstitute.Substitute.For<FlowOS.Web.Access.ISpaceAccessClient>();
        NSubstitute.SubstituteExtensions.ReturnsForAnyArgs(spaceAccess.GetAsync(default, default, default), new FlowOS.Web.Access.SpaceAccessView([], [], true));
        NSubstitute.SubstituteExtensions.ReturnsForAnyArgs(spaceAccess.GetSolelyOwnedSpacesAsync(default, default), new List<FlowOS.Web.Access.OwnedSpaceView>());
        Services.AddScoped(_ => spaceAccess);

        // #6368 — FlowDock renders the launcher sheet when «Меню» is pressed; the sheet imports
        // js/sheet-swipe.js for swipe-to-close and focuses itself on open (#6392). The dock is shell
        // chrome and renders across much of this suite, so its sheet's interop is declared once here (same reasoning
        // as flow-ring.js above); a class that asserts on it registers its own.
        var launcherSheet = JSInterop.SetupModule($"./js/sheet-swipe.js?v={FlowOS.Web.AssetVersion.Current}");
        launcherSheet.SetupVoid("attach", _ => true).SetVoidResult();
        launcherSheet.SetupVoid("detach", _ => true).SetVoidResult();
        launcherSheet.SetupVoid("focusSearch", _ => true).SetVoidResult();
        // #12119 — every void call here carries a result: a handler declared without one leaves the awaited call pending,
        // and a component whose OnAfterRenderAsync reaches it (FlowMasterDetail's sheet attach) hangs the test under load.
        // D41-F3 (#7613) — every sheet panel also imports js/sheet-focus.js (focus to the title, Tab trap, return to the opener).
        var sheetFocus = JSInterop.SetupModule($"./js/sheet-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        sheetFocus.SetupVoid("attach", _ => true).SetVoidResult();
        sheetFocus.SetupVoid("detach", _ => true).SetVoidResult();
        // D41-F4 (#7613) — FlowMasterDetail moves the focus into its panel on open and back to the row on close.
        var panelFocus = JSInterop.SetupModule($"./js/panel-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        panelFocus.SetupVoid("open", _ => true).SetVoidResult();
        panelFocus.SetupVoid("close", _ => true).SetVoidResult();
        // D41-F6a (#7752) — FlowConfirmStep moves the focus on entry and back on «Назад».
        var confirmStep = JSInterop.SetupModule($"./js/confirm-step.js?v={FlowOS.Web.AssetVersion.Current}");
        confirmStep.SetupVoid("enter", _ => true).SetVoidResult();
        confirmStep.SetupVoid("leave", _ => true).SetVoidResult();
        JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true).SetVoidResult();

        // #6172 — MainLayout mounts FlowHeaderSearch, which injects CrossFeedSearch. It resolves the feed
        // store lazily, from a child scope, only when a search is opened — so registering it costs a test
        // that never searches nothing, and a test that does registers its own IActiveFeedStore.
        Services.AddScoped<FlowOS.Web.Feed.CrossFeedSearch>();
        // #13990 — the catalogue «Заняття» reads through the server's own reader, over whatever client and resolver a test puts under it.
        Services.AddScoped<FlowOS.Web.ClassCatalogue.IClassCatalogueReader, FlowOS.Web.ClassCatalogue.ClassCatalogueReader>();

        // FlowEntityPicker (client/slot/product pickers) injects EntityPickerLoadGate (#2015).
        Services.AddScoped<FlowOS.Web.Components.Shared.EntityPickerLoadGate>();

        // FeedPage/EventDetail inject IFollowClient (FeedPage reads it for the «Обране» empty-reason #2781).
        // A default no-op so any FeedPage-family test resolves it; a test needing real follow behaviour
        // registers its own after base setup (last registration wins).
        Services.AddScoped<FlowOS.Web.Student.IFollowClient, NullFollowClientBase>();

        // EventDetail asks what the viewer may see of a class (#8350); the default is «no relation».
        Services.AddScoped<FlowOS.Web.Scheduling.IEventAccessClient>(_ => new FakeEventAccessClient());

        // EventDetail asks the roster of a class its viewer leads and owns the space of (EventOwnerLeads, #8350); the default is «not the leader, not the host»: null.
        // The space's roster with nobody on it: the owner view an editor is drawn since the fallback «Хто записався» list went (#12188 layer 6). A test of a failed read registers a fake that answers null.
        Services.AddScoped<FlowOS.Web.Booking.IClassRosterClient>(_ => new FakeClassRosterClient(new FlowOS.Web.Booking.ClassRosterView(FlowOS.Web.Booking.ClassRosterRole.Space, 12, 0, 0, 0, 0, 0, 0L, [], [])));
        Services.AddScoped<FlowOS.Web.Booking.IOwnClassRosterClient>(_ => new FakeOwnClassRosterClient());

        // «Розсилка» of a class that has no studio (#11577): the default is «not the owner»: NotFound.
        Services.AddScoped<FlowOS.Web.Conversations.IOwnClassBroadcastClient>(_ => new FakeOwnClassBroadcastClient());

        // The mark «оплачено» of a class that has no studio (#11577): the default is «not the owner»: NotFound.
        Services.AddScoped<FlowOS.Web.Booking.IOwnClassPaymentClient>(_ => new FakeOwnClassPaymentClient());

        // EventDetail asks, of a leader who is not the host of the space, why they could not add a booking (D52-E10, #9904); the default is «nothing in the way, nobody to add».
        Services.AddScoped<FlowOS.Web.Booking.ILeaderAddClient>(_ => new FakeLeaderAddClient());

        // AccountLayout/LandingLayout inject PersistentComponentState to survive the theme value
        // across the prerender → interactive-circuit transition (#2398). Real ASP.NET Core apps get
        // this from the hosting pipeline; bUnit doesn't wire one up, so register a real (empty)
        // instance via ComponentStatePersistenceManager the same way the framework does.
        Services.AddScoped(sp => new ComponentStatePersistenceManager(
            sp.GetRequiredService<ILoggerFactory>().CreateLogger<ComponentStatePersistenceManager>()).State);

        // LandingLayout resolves IHostEnvironment to decide whether the public surface tells search
        // engines not to index it (#3783). Default here is non-Production ("Test"), matching every
        // WebApplicationFactory-based host in this repo; a test exercising the Production branch
        // registers its own FakeHostEnvironment (last registration wins).
        Services.AddSingleton<IHostEnvironment>(new FakeHostEnvironment("Test"));

        // #5619 — FeedPage now mounts PasskeyPrompt. Default: never offer (the quiet state — no
        // existing FeedPage test starts seeing the banner); a test about the offer itself registers
        // its own fake (last registration wins), same convention as every Null* default in this file.
        Services.AddScoped<FlowOS.Web.Account.IPasskeyPromptClient, NullPasskeyPromptClient>();

        // #5720 — PersonalInfoSettingsBody's social-media-link read/write moved off the circuit-scoped
        // UserManager. Default: no link on record, writes no-op; a test about the row registers its own
        // fake (last registration wins), same convention as every Null* default in this file.
        Services.AddScoped<FlowOS.Web.Account.IPersonalInfoIdentityClient, NullPersonalInfoIdentityClient>();

        // #5355 / DEC-122 (channel order reversed by DEC-152) ruling 7 — SignInPage asks whether an SMS channel exists before offering it,
        // so every suite that renders the door needs this port present or the render throws. The default
        // is CONFIGURED, which preserves what those suites already assert (the alternative is on screen)
        // rather than silently rewriting them; the unconfigured world is opted into per-test by
        // registering another FakeSmsChannelAvailability(false) after this one.
        Services.AddSingleton<FlowOS.Modules.Platform.Application.Identity.ISmsChannelAvailability>(
            new FakeSmsChannelAvailability(isConfigured: true));
    }

    protected sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "FlowOS.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        // Unused by IsProduction()/layout rendering — never read in these tests.
        public IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    // #4518 — default double for IGoogleMapsEmbedKeyProbe: always reports usable, matching every other
    // Null*/Always* default in this file (the quiet state, unchanged behaviour for tests not about it).
    private sealed class AlwaysUsableGoogleMapsEmbedKeyProbe : FlowOS.Web.Maps.IGoogleMapsEmbedKeyProbe
    {
        public bool IsUsable(string apiKey, string refererOrigin) => true;
    }

    // #6490 — GrantsPro true by default: FlowAccountMenu's «Розблокувати Pro» row stays hidden for every
    // test not specifically about it. A test that means to show it registers its own fake reporting false.
    private sealed class NullSubscriptionBillingClient : ISubscriptionBillingClient
    {
        private static readonly SubscriptionBillingView Grants = new(
            SubscriptionViewState.Active, null, null, null, null, null, CancelRequested: false, GrantsPro: true);

        public Task<SubscriptionBillingView> GetForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken)
            => Task.FromResult(Grants);

        public Task<SubscriptionBillingView> GetForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
            => Task.FromResult(Grants);

        public Task<SubscriptionPurchaseResult> StartPurchaseForTenantAsync(
            TenantId tenant, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId buyer, FlowOS.Modules.Platform.Domain.Subscriptions.BillingPeriod period, string? resultUrl,
            IReadOnlyList<FlowOS.Modules.Platform.Application.Billing.AcceptedTermsEdition> acceptedTermsShown, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SubscriptionPurchaseResult> StartPurchaseForPractitionerAsync(
            PlatformActorId actor, FlowOS.Modules.Platform.Domain.Subscriptions.BillingPeriod period, string? resultUrl,
            IReadOnlyList<FlowOS.Modules.Platform.Application.Billing.AcceptedTermsEdition> acceptedTermsShown, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SubscriptionCancellationResult> RequestCancellationForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SubscriptionCancellationResult> RequestCancellationForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SignerIdentityResult> SetSignerIdentityForPractitionerAsync(
            PlatformActorId actor, string fullName, FlowOS.Modules.Platform.Domain.Subscriptions.SignerRole role, string? taxIdentifier, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SignerIdentityResult> SetSignerIdentityForTenantAsync(
            TenantId tenant, string fullName, FlowOS.Modules.Platform.Domain.Subscriptions.SignerRole role, string? taxIdentifier, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<FlowOS.Modules.Platform.Application.Billing.AcceptedTermsEdition>> GetTermsInForceAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Modules.Platform.Application.Billing.AcceptedTermsEdition>>([]);
    }

    private sealed class NullFeedReadState : IFeedReadState
    {
        public Task<IReadOnlyDictionary<string, int?>> GetCountsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> cellIds, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyDictionary<string, int?>>(new Dictionary<string, int?>());

        public Task<bool> MarkCellReadAsync(PlatformActorId actorId, TenantId? tenantId, string cellId, CancellationToken cancellationToken)
            => Task.FromResult(false);

        public Task<bool> MarkRowReadAsync(PlatformActorId actorId, Guid rowId, CancellationToken cancellationToken)
            => Task.FromResult(false);
    }

    private sealed class NullClassMoneyClient : FlowOS.Web.Notifications.ActionItems.IClassMoneyClient
    {
        public Task<IReadOnlyDictionary<Guid, FlowOS.Web.Notifications.ActionItems.ClassMoney>> GetAsync(
            IReadOnlyList<FlowOS.Web.Notifications.ActionItems.ActionItemRow> rows, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<Guid, FlowOS.Web.Notifications.ActionItems.ClassMoney>>(new Dictionary<Guid, FlowOS.Web.Notifications.ActionItems.ClassMoney>());
    }

    private sealed class NullActionItemsClient : FlowOS.Web.Notifications.ActionItems.IActionItemsClient
    {
        public Task<IReadOnlyList<FlowOS.Web.Notifications.ActionItems.ActionItemRow>> GetClosedAsync(Guid actorId, int take, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Notifications.ActionItems.ActionItemRow>>([]);
        public Task<IReadOnlyList<FlowOS.Web.Notifications.ActionItems.ActionItemRow>> GetOpenAsync(Guid actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Notifications.ActionItems.ActionItemRow>>([]);
        public Task<bool> DismissAsync(Guid actorId, Guid itemId, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class NullPersonalNotificationsClient : IPersonalNotificationsClient
    {
        public Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetMyNotificationsAsync(Guid actorId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success([]));
        public Task<NotificationsAdminResult<int>> GetMyUnreadCountAsync(Guid actorId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<int>.Success(0));
        public Task<NotificationsAdminResult<bool>> MarkMyNotificationsReadAsync(Guid actorId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<bool>.Success(true));
        public Task<NotificationsAdminResult<bool>> MarkOneReadAsync(Guid actorId, Guid notificationId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<bool>.Success(true));
    }

    private sealed class NoHelpChoice : FlowOS.Web.Help.IHelpChoiceClient
    {
        public Task<FlowOS.Web.Help.HelpChoice> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult(new FlowOS.Web.Help.HelpChoice(null, null, HasClasses: false, Playful: true));
    }

    private sealed class NoWaiterHint : FlowOS.Web.Feed.IWaiterHintClient
    {
        public Task<FlowOS.Web.Feed.WaiterHint?> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.Feed.WaiterHint?>(null);

        public Task<bool> IsStillOpenAsync(FlowOS.Web.Feed.WaiterHint hint, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class NoNextClass : FlowOS.Web.Feed.INextClassReader
    {
        public Task<FlowOS.Web.Feed.NextClass?> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.Feed.NextClass?>(null);
    }

    private sealed class NoNextClassOffer : FlowOS.Web.Feed.INextClassClient
    {
        public Task<FlowOS.Web.Feed.NextClass?> GetAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.Feed.NextClass?>(null);

        public Task HideAsync(PlatformActorId actor, Guid afterSlotId, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    // Renders nothing and sends nothing — a test that exercises the send sheet registers its own.
    // #7477 — nothing is closed in a fresh test; a ✕ is accepted and forgotten.
    private sealed class NullHiddenBannerClient : FlowOS.Web.Notifications.IHiddenBannerClient
    {
        public Task<IReadOnlyList<FlowOS.Modules.Notifications.Application.Queries.HiddenBannerDto>> GetAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FlowOS.Modules.Notifications.Application.Queries.HiddenBannerDto>>([]);

        public Task HideAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, FlowOS.Modules.Notifications.Domain.ValueObjects.HiddenBannerKind kind, Guid slotId, DateTimeOffset? alarmSinceUtc, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class NeverBookedInstallPromptSignals : FlowOS.Web.Booking.IInstallPromptSignals
    {
        public Task<bool> HasBookedAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class DefaultCountdownClient : FlowOS.Web.Notifications.ICountdownClient
    {
        public Task<FlowOS.Modules.Notifications.Domain.Taxonomy.CountdownThreshold> GetAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Modules.Notifications.Domain.Taxonomy.CountdownThresholdDefault.Value);

        public Task SetAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, FlowOS.Modules.Notifications.Domain.Taxonomy.CountdownThreshold threshold, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class NeverQuietEventSoundQuietHours : FlowOS.Web.Notifications.IEventSoundQuietHours
    {
        public Task<bool> IsQuietAsync(Guid actorId, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class NullNotificationsAdminClient : FlowOS.Web.Notifications.INotificationsAdminClient
    {
        public Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPlatformPreferencesAsync(Guid actorId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>.Success((IReadOnlyList<NotificationPreferenceDto>)[]));

        public Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPlatformPreferenceAsync(Guid actorId, string notificationType, NotificationChannel channel, bool isEnabled, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<IReadOnlyList<FlowOS.Modules.Notifications.Application.Queries.NotificationDto>>> GetPendingAsync(Guid tenantId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<FlowOS.Modules.Notifications.Application.Queries.NotificationDto>> RequestAsync(Guid tenantId, FlowOS.Web.Notifications.NotificationRequestInput input, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<IReadOnlyList<FlowOS.Modules.Notifications.Application.Queries.NotificationPreferenceDto>>> GetPreferencesAsync(Guid tenantId, string recipientId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<FlowOS.Modules.Notifications.Application.Queries.NotificationPreferenceDto>> SetPreferenceAsync(Guid tenantId, string recipientId, string notificationType, FlowOS.Modules.Notifications.Domain.ValueObjects.NotificationChannel channel, bool isEnabled, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<int>> GetUnreadCountAsync(Guid tenantId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<bool>> MarkAllReadAsync(Guid tenantId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, string>> GetStudioLogoRefsAsync(IReadOnlyCollection<Guid> tenantIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<FlowOS.Modules.Notifications.Application.Queries.TenantNotificationDefaultsDto>> GetTenantDefaultsAsync(Guid tenantId, CancellationToken ct)
            => Task.FromResult(FlowOS.Web.Notifications.NotificationsAdminResult<FlowOS.Modules.Notifications.Application.Queries.TenantNotificationDefaultsDto>.Success(
                FlowOS.Modules.Notifications.Application.Queries.TenantNotificationDefaultsDto.Default));

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<FlowOS.Modules.Notifications.Application.Queries.TenantNotificationDefaultsDto>> SetTenantDefaultsAsync(Guid tenantId, bool operationalEnabled, bool emailEnabledByDefault, bool telegramEnabledByDefault, CancellationToken ct)
            => Task.FromResult(FlowOS.Web.Notifications.NotificationsAdminResult<FlowOS.Modules.Notifications.Application.Queries.TenantNotificationDefaultsDto>.Success(
                FlowOS.Modules.Notifications.Application.Queries.TenantNotificationDefaultsDto.Default with { OperationalEnabled = operationalEnabled, EmailEnabledByDefault = emailEnabledByDefault, TelegramEnabledByDefault = telegramEnabledByDefault }));

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<FlowOS.Modules.Notifications.Application.Queries.TenantNotificationDefaultsDto>> SetTenantDefaultQuietHoursAsync(Guid tenantId, bool enabled, TimeOnly start, TimeOnly end, string timeZoneId, CancellationToken ct)
            => Task.FromResult(FlowOS.Web.Notifications.NotificationsAdminResult<FlowOS.Modules.Notifications.Application.Queries.TenantNotificationDefaultsDto>.Success(
                FlowOS.Modules.Notifications.Application.Queries.TenantNotificationDefaultsDto.Default with { QuietHoursEnabled = enabled, QuietHoursStart = start, QuietHoursEnd = end, QuietHoursTimeZoneId = timeZoneId }));

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<QuietHoursDto>> GetQuietHoursAsync(
            Guid actorId, string fallbackTimeZoneId, CancellationToken ct)
            => Task.FromResult(FlowOS.Web.Notifications.NotificationsAdminResult<QuietHoursDto>.Success(
                QuietHoursDto.Disabled(fallbackTimeZoneId)));

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<QuietHoursDto>> SetQuietHoursExceptionsAsync(
            Guid actorId, FlowOS.Modules.Notifications.Domain.Taxonomy.QuietHoursPassThrough passThrough, string timeZoneId, CancellationToken ct)
            => Task.FromResult(FlowOS.Web.Notifications.NotificationsAdminResult<QuietHoursDto>.Success(
                QuietHoursDto.Disabled(timeZoneId) with { PassThrough = passThrough }));

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<QuietHoursDto>> SetQuietHoursAsync(
            Guid actorId, bool isEnabled, TimeOnly start, TimeOnly end, string timeZoneId, CancellationToken ct)
            => Task.FromResult(FlowOS.Web.Notifications.NotificationsAdminResult<QuietHoursDto>.Success(
                new QuietHoursDto(isEnabled, start, end, timeZoneId)));

        public Task<FlowOS.Web.Notifications.PushRelations> GetPushRelationsAsync(Guid actorId, CancellationToken ct) =>
            Task.FromResult(new FlowOS.Web.Notifications.PushRelations(false, false, false));

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<DigestPreferenceDto>> GetDigestCadenceAsync(
            Guid actorId, CancellationToken ct)
            => Task.FromResult(FlowOS.Web.Notifications.NotificationsAdminResult<DigestPreferenceDto>.Success(
                DigestPreferenceDto.Default()));

        public Task<FlowOS.Web.Notifications.NotificationsAdminResult<DigestPreferenceDto>> SetDigestCadenceAsync(
            Guid actorId, FlowOS.Modules.Notifications.Domain.ValueObjects.DigestCadence cadence, CancellationToken ct)
            => Task.FromResult(FlowOS.Web.Notifications.NotificationsAdminResult<DigestPreferenceDto>.Success(
                new DigestPreferenceDto(cadence)));
    }

    private sealed class NullRescheduleClient : FlowOS.Web.Booking.IRescheduleClient
    {
        public Task<IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.AvailableSlotDto>> GetCandidateSlotsAsync(
            Guid tenantId, Guid excludeSlotId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.AvailableSlotDto>>([]);

        public Task<FlowOS.Web.Booking.RescheduleOutcome> RescheduleAsync(
            Guid originalSlotId, Guid originalBookingId, Guid newSlotId,
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actor, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Web.Booking.RescheduleOutcome.Rescheduled);

        // #6223 — host transfer. Stubbed the same way as RescheduleAsync above: a default happy path so
        // every test not specifically about transfer keeps compiling and passing unchanged.
        public Task<FlowOS.Web.Booking.RescheduleOutcome> TransferAsync(
            Guid originalSlotId, Guid originalBookingId, Guid newSlotId, Guid clientId, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Web.Booking.RescheduleOutcome.Rescheduled);

        public Task<IReadOnlyDictionary<Guid, FlowOS.Web.Booking.RescheduleOutcome>> TransferParticipantsAsync(
            Guid originalSlotId, Guid newSlotId, IReadOnlyList<(Guid BookingId, Guid ClientId)> participants,
            CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyDictionary<Guid, FlowOS.Web.Booking.RescheduleOutcome>>(
                participants.ToDictionary(p => p.BookingId, _ => FlowOS.Web.Booking.RescheduleOutcome.Rescheduled));
    }

    private sealed class NullBookingAdminClient : FlowOS.Web.Booking.IBookingAdminClient
    {
        public Task<IReadOnlyList<FlowOS.Web.Booking.TenantBookingView>> GetInWindowAsync(
            TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Booking.TenantBookingView>>([]);
        public Task<IReadOnlyList<FlowOS.Web.Booking.TenantBookingView>> GetForTeacherInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Booking.TenantBookingView>>([]);

        public Task<FlowOS.Web.Booking.VenuelessCancelEligibility> GetVenuelessCancelEligibilityAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task CancelVenuelessBookingAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid bookingId, Guid slotId, string reasonCode, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.Booking.Application.Queries.BookingDto> CancelBookingWithReasonAsync(
            TenantId tenantId, Guid bookingId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<TimeSpan> GetCancellationWindowAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(TimeSpan.FromHours(24));

        public Task<FlowOS.BuildingBlocks.Application.Pagination.PagedResult<FlowOS.Modules.Booking.Application.Queries.BookingDto>> GetClientBookingsAsync(
            TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Booking.Application.Queries.BookingDto> CreateBookingAsync(
            TenantId tenantId, Guid clientId, Guid slotId, int slotCapacity, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Scheduling.Application.Queries.ClassAvailabilityDto?> GetSlotAvailabilityAsync(
            TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Modules.Scheduling.Application.Queries.ClassAvailabilityDto?>(null);

        public Task<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingDto>> GetSlotBookingsAsync(
            TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingDto>>([]);
    }

    private sealed class AllowingClientNoteAccess : FlowOS.Web.CRM.IClientNoteAccess
    {
        public Task<bool> CanAccessAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId space, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? viewer, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }

    private sealed class NullClientCardFactsClient : FlowOS.Web.CRM.IClientCardFactsClient
    {
        public Task<FlowOS.Web.CRM.ClientCardFacts> GetAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, FlowOS.Modules.CRM.Application.Queries.ClientDto client, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? viewer, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Web.CRM.ClientCardFacts.None);
    }

    private sealed class NullClientVisitsClient : FlowOS.Web.CRM.IClientVisitsClient
    {
        public Task<IReadOnlyDictionary<Guid, FlowOS.Web.CRM.ClientVisitSummary>> GetSummariesAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, IReadOnlyCollection<FlowOS.Modules.CRM.Application.Queries.ClientDto> clients, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyDictionary<Guid, FlowOS.Web.CRM.ClientVisitSummary>>(new Dictionary<Guid, FlowOS.Web.CRM.ClientVisitSummary>());

        public Task<IReadOnlyList<FlowOS.Web.People.StudentVisit>> GetVisitsAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, FlowOS.Modules.CRM.Application.Queries.ClientDto client, DateTimeOffset now, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.People.StudentVisit>>([]);
    }

    private sealed class NullCrmAdminClient : FlowOS.Web.CRM.ICrmAdminClient
    {
        public Task<FlowOS.Modules.CRM.Application.Queries.MergeCandidates> GetMergeCandidatesAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid startedFrom, string? searchTerm, CancellationToken cancellationToken) => Task.FromResult(FlowOS.Modules.CRM.Application.Queries.MergeCandidates.None);
        public Task<FlowOS.Modules.CRM.Application.Queries.ClientDto> MergeClientsAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid survivorId, Guid retiredId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.BuildingBlocks.Application.Pagination.PagedResult<FlowOS.Modules.CRM.Application.Queries.ClientDto>> SearchClientsAsync(
            TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.BuildingBlocks.Application.Pagination.PagedResult<FlowOS.Modules.CRM.Application.Queries.ClientDto>([], 0, page, pageSize));
        public Task<IReadOnlyList<FlowOS.Modules.CRM.Application.Queries.ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Modules.CRM.Application.Queries.ClientDto>>([]);
        public Task<FlowOS.Modules.CRM.Application.Queries.ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.CRM.ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Modules.CRM.Application.Queries.ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        // #6365 — the visitor door composes this call directly (EventDetail.ConfirmVisitorAddAsync); tests
        // for that path register their own FakeCrmAdminClient, so a stub here need not be reachable.
        public Task<FlowOS.Modules.CRM.Application.Queries.ClientDto> CreateAnonymousVisitorAsync(TenantId tenantId, string? displayLabel, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Modules.CRM.Application.Queries.ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Modules.CRM.Application.Queries.ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Modules.CRM.Application.Queries.ClientDto> ReactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Modules.CRM.Application.Queries.ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Modules.CRM.Application.Queries.ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Modules.CRM.Application.Queries.ClientDto?>(null);
        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>>([]);
    }

    private sealed class NullStudentWaitlistClient : FlowOS.Web.Booking.IStudentWaitlistClient
    {
        public Task<IReadOnlyList<FlowOS.Web.Booking.StudentQueuedEntryDto>> GetQueuedAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Booking.StudentQueuedEntryDto>>([]);

        public Task<bool> LeaveAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid entryId, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class NullWaitlistClient : FlowOS.Web.Booking.IWaitlistClient
    {

        public Task<IReadOnlyList<FlowOS.Web.Booking.WaitlistRowView>> GetInWindowAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Booking.WaitlistRowView>>([]);
        public Task<IReadOnlyList<FlowOS.Web.Booking.WaitlistRowView>> GetForTeacherInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Booking.WaitlistRowView>>([]);

        public Task<FlowOS.Modules.Booking.Application.Queries.WaitlistDto> JoinAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, FlowOS.Modules.Booking.Domain.ValueObjects.ClientId clientId,
            FlowOS.Modules.Booking.Domain.ValueObjects.SlotId slotId, int slotCapacity, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Booking.Application.Queries.WaitlistDto?> GetEntryAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, FlowOS.Modules.Booking.Domain.ValueObjects.ClientId clientId,
            FlowOS.Modules.Booking.Domain.ValueObjects.SlotId slotId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task LeaveAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId,
            FlowOS.Modules.Booking.Domain.ValueObjects.WaitlistEntryId entryId, CancellationToken ct)
            => throw new NotSupportedException();
    }

    private sealed class NullPastClassClient : FlowOS.Web.Profile.IPastClassClient
    {
        public Task<FlowOS.Web.Profile.PastClassDto?> GetAsync(
            Guid slotId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId viewer, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Web.Profile.PastClassDto?>(null);
    }

    private sealed class NullSignUpListClient : FlowOS.Web.Scheduling.ISignUpListClient
    {
        public Task<FlowOS.Web.Scheduling.SignUpListView?> GetAsync(
            Guid slotId, System.Security.Claims.ClaimsPrincipal viewer, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Web.Scheduling.SignUpListView?>(null);
    }

    // #6547 — default double for IStudentBookingClient: empty everywhere, matching every other Null*
    // default in this file. A test about the «Заняття разом» region itself registers its own fake.
    private sealed class NullStudentBookingClient : FlowOS.Web.Booking.IStudentBookingClient
    {
        public Task<IReadOnlyList<FlowOS.Web.Booking.EnrichedBookingDto>> GetUpcomingBookingsAsync(
            PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Booking.EnrichedBookingDto>>([]);

        public Task<IReadOnlyList<FlowOS.Web.Booking.EnrichedBookingDto>> GetBookingHistoryAsync(
            PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Booking.EnrichedBookingDto>>([]);

        public Task<IReadOnlyList<FlowOS.Web.Booking.EnrichedBookingDto>> GetBookingHistoryWithTeacherAsync(
            PlatformActorId studentActorId, PlatformActorId teacherActorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Booking.EnrichedBookingDto>>([]);
    }

    // ADR-0031 — the device side of the offline snapshot: switched off and empty, so a page that mounts the writer or the setting draws and writes nothing.
    private sealed class NullOfflineSnapshotStore : FlowOS.Web.Offline.IOfflineSnapshotStore
    {
        public ValueTask<bool> IsEnabledAsync(Guid actorId) => ValueTask.FromResult(false);

        public ValueTask<bool> OfferShownAsync(Guid actorId) => ValueTask.FromResult(false);

        public ValueTask SetEnabledAsync(Guid actorId, bool on) => ValueTask.CompletedTask;

        public ValueTask<bool> WriteAsync(Guid actorId, string scope, IReadOnlyList<FlowOS.Web.Offline.OfflineSnapshotEntry> entries, DateTimeOffset sessionEndsAtUtc)
            => ValueTask.FromResult(false);

        public ValueTask SyncAsync(Guid actorId, string scope) => ValueTask.CompletedTask;

        public ValueTask ClearSnapshotAsync() => ValueTask.CompletedTask;

        public ValueTask<FlowOS.Web.Offline.SavedSchedule?> ReadAsync(string language) => ValueTask.FromResult<FlowOS.Web.Offline.SavedSchedule?>(null);

        public ValueTask ClearAllAsync() => ValueTask.CompletedTask;
    }

    private sealed class UnavailableGeoHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
    }

    private sealed class FakeDisciplineTaxonomyReader : FlowOS.BuildingBlocks.Domain.Taxonomy.IDisciplineTaxonomyReader
    {
        private static readonly IReadOnlyList<FlowOS.BuildingBlocks.Domain.Taxonomy.DisciplineTaxonomyEntry> Entries =
        [
            new("Hatha", "Earth", "Хатха"),
            new("Vinyasa", "Wood", "Віньяса"),
            new("Yin", "Metal", "Інь-йога"),
            new("Pilates", "Earth", "Пілатес"),
        ];

        public bool TryGetElement(string disciplineName, out string element)
        {
            var entry = Entries.FirstOrDefault(e => string.Equals(e.Name, disciplineName, StringComparison.OrdinalIgnoreCase));
            element = entry?.Element!;
            return entry is not null;
        }

        public IReadOnlyList<FlowOS.BuildingBlocks.Domain.Taxonomy.DisciplineTaxonomyEntry> GetAll() => Entries;
    }

    private sealed class NullActiveFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FlowOS.Web.Feed.FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Feed.FeedGroup>>([]);
    }

    private sealed class NullPractitionerScheduleClient : IPractitionerScheduleClient
    {
        public Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
            PlatformActorId actorId, IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PractitionerCalendarDayDto>>([]);

        public Task<IReadOnlyList<ScheduleSlotDto>> GetUnclaimedOpenSlotsAsync(
            TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleSlotDto>>([]);

        public Task<ScheduleSlotDto> ClaimSlotAsync(
            TenantId tenantId, Guid slotId, PlatformActorId practitionerActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // #4087
    private sealed class NullPublicScheduleClient : IPublicScheduleClient
    {
        public Task<FlowOS.Web.Scheduling.CatalogSchedule> GetCatalogScheduleAsync(FlowOS.Web.Scheduling.CatalogScheduleRequest request, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Scheduling.CatalogSchedule(new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>(), new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>()));

        public Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<AvailableSlotDto>)>((null, []));

        public Task<IReadOnlyList<PublicPractitionerSessionDto>> GetUpcomingClassesByInstructorAsync(
            Guid instructorActorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PublicPractitionerSessionDto>>([]);

        public Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial)> GetPublicCalendarAsync(
            string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<PublicClassSlot>, TrialClassPolicyResult)>((null, [], TrialClassPolicyResult.Disabled));

        public Task<PublicSlotLookup> GetSlotDetailAsync(
            string tenantSlug, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(new PublicSlotLookup(null, AlreadyStarted: false));

        public Task<StudioNapProfile?> GetStudioNapProfileAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<StudioNapProfile?>(null);

        public Task<string?> GetStudioFeedSubscribeUrlAsync(
            string tenantSlug, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);
    }

    // #7380
    private sealed class NullStudioPublicLinkClient : FlowOS.Web.Booking.IStudioPublicLinkClient
    {
        public Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);
    }

    // #7249
    private sealed class NullBookingWidgetSettingsClient : FlowOS.Web.Booking.IBookingWidgetSettingsClient
    {
        private static readonly FlowOS.Modules.Booking.Application.Queries.BookingWidgetSettingsDto Defaults =
            new([], "#495e30", "#ebe2cf", FlowOS.Modules.Booking.Domain.ValueObjects.WidgetFirstStep.Discipline);

        public Task<FlowOS.Web.Booking.BookingWidgetSettingsView> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Booking.BookingWidgetSettingsView(false, null, Defaults));

        public Task<FlowOS.Modules.Booking.Application.Queries.BookingWidgetSettingsDto> AddOriginAsync(TenantId tenantId, string origin, CancellationToken cancellationToken)
            => Task.FromResult(Defaults);

        public Task<FlowOS.Modules.Booking.Application.Queries.BookingWidgetSettingsDto> RemoveOriginAsync(TenantId tenantId, string origin, CancellationToken cancellationToken)
            => Task.FromResult(Defaults);

        public Task<FlowOS.Modules.Booking.Application.Queries.BookingWidgetSettingsDto> SetColourAsync(TenantId tenantId, string colourHex, CancellationToken cancellationToken)
            => Task.FromResult(Defaults);

        public Task<FlowOS.Modules.Booking.Application.Queries.BookingWidgetSettingsDto> SetFirstStepAsync(TenantId tenantId, FlowOS.Modules.Booking.Domain.ValueObjects.WidgetFirstStep firstStep, CancellationToken cancellationToken)
            => Task.FromResult(Defaults);
    }

    // #4087
    private sealed class NullClassDefaultsClient : FlowOS.Web.Scheduling.IClassDefaultsClient
    {
        public Task<FlowOS.Web.Scheduling.ClassDefaults> GetForTeacherAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Web.Scheduling.ClassDefaults.None);

        public Task<FlowOS.Web.Scheduling.ClassDefaults> GetForStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Web.Scheduling.ClassDefaults.None);

        public Task<int> GetLowAttendanceHoursAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Modules.Platform.Domain.Tenants.Tenant.DefaultLowAttendanceWarningHours);

        public Task SetForTeacherAsync(PlatformActorId actorId, FlowOS.Web.Scheduling.ClassDefaults defaults, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetForStudioAsync(TenantId tenantId, FlowOS.Web.Scheduling.ClassDefaults defaults, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetLowAttendanceRuleForStudioAsync(TenantId tenantId, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? cancel, int? remindBelow, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetLowAttendanceHoursForStudioAsync(TenantId tenantId, int hours, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    private sealed class NullCollaborationClient : ICollaborationClient
    {
        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(true);

        public Task<CollaborationDto> InviteAsync(
            TenantId tenantId, PlatformActorId actorId, FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty invitedBy, CancellationToken cancellationToken,
            Guid? targetStudioInstructorId = null)
            => throw new NotSupportedException();

        public Task<CollaborationDto> AcceptAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty acceptedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> DeclineAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty declinedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> WithdrawAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty withdrawnBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> PauseAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty pausedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> ResumeAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty resumedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<CollaborationDto> EndAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, string reasonCode, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty endedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> GrantPorukaAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, bool isEmergingTalent, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty grantedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // #4953
    private sealed class NullTeacherStudentEdgeClient : FlowOS.Web.Relationships.ITeacherStudentEdgeClient
    {
        public Task EstablishAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SeverAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<IReadOnlyList<PlatformActorId>> GetStudentsAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PlatformActorId>>([]);



        public Task<bool> HasOpenChannelAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }

    // #6292
    private sealed class NullCollaborationRecommendationClient : FlowOS.Web.Relationships.ICollaborationRecommendationClient
    {
        public Task<FlowOS.Web.Relationships.RecommendationViewerState> GetViewerStateAsync(
            PlatformActorId viewer, PlatformActorId practitioner, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Web.Relationships.RecommendationViewerState.Empty);

        public Task RecommendAsync(
            PlatformActorId recommender, FlowOS.Modules.Relationships.Domain.ValueObjects.RecommendationDirection direction,
            PlatformActorId practitioner, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studio, string? note, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<FlowOS.Web.Relationships.RecipientRecommendation?> GetForRecipientAsync(
            FlowOS.Modules.Relationships.Domain.ValueObjects.CollaborationRecommendationId recommendationId, PlatformActorId viewer, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Web.Relationships.RecipientRecommendation?>(null);

        public Task DismissAsync(
            FlowOS.Modules.Relationships.Domain.ValueObjects.CollaborationRecommendationId recommendationId, PlatformActorId viewer, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    private sealed class NullSessionInterestClient : FlowOS.Web.Relationships.ISessionInterestClient
    {
        public Task<FlowOS.Modules.Relationships.Domain.ValueObjects.SessionInterestRequestId> RequestAsync(
            PlatformActorId studentId, PlatformActorId practitionerId, DateTimeOffset windowStartsAt,
            FlowOS.Modules.Relationships.Domain.ValueObjects.SessionFormat format, string? note, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? studioHint, string? discipline, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Modules.Relationships.Domain.ValueObjects.SessionInterestRequestId.New());

        public Task<IReadOnlyList<FlowOS.Web.Relationships.SessionInterestInboxRow>> GetInboxAsync(
            PlatformActorId practitionerId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Relationships.SessionInterestInboxRow>>([]);

        public Task AcknowledgeAsync(
            PlatformActorId practitionerId, FlowOS.Modules.Relationships.Domain.ValueObjects.SessionInterestRequestId requestId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<IReadOnlyList<FlowOS.Web.Relationships.SessionInterestInboxRow>> GetOwnAsync(
            PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Relationships.SessionInterestInboxRow>>([]);

        public Task WithdrawAsync(
            PlatformActorId studentId, FlowOS.Modules.Relationships.Domain.ValueObjects.SessionInterestRequestId requestId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task DeclineAsync(
            PlatformActorId practitionerId, FlowOS.Modules.Relationships.Domain.ValueObjects.SessionInterestRequestId requestId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task LinkSessionAsync(
            PlatformActorId practitionerId, FlowOS.Modules.Relationships.Domain.ValueObjects.SessionInterestRequestId requestId, Guid sessionId, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    // #4468
    private sealed class NullStudioInstructorClient : IStudioInstructorClient
    {
        public Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, string? avatarUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.StudioLeaderDto>> GetLeadersAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.StudioLeaderDto>>([]);
        public Task<StudioInstructorDto> CreateWithPhoneAsync(TenantId tenantId, string displayName, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task UpdateAsync(TenantId tenantId, Guid instructorId, string displayName, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task SetShowOnPublicPageAsync(TenantId tenantId, Guid instructorId, bool show, CancellationToken ct) => throw new NotSupportedException();
        public Task ArchiveAsync(TenantId tenantId, Guid instructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> ReplaceFutureClassesAsync(TenantId tenantId, Guid fromInstructorId, Guid toInstructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudioInstructorDto>>([]);

        public Task<string> UploadInstructorAvatarAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task DeleteAsync(TenantId tenantId, Guid instructorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class NullHostPaymentClient : IHostPaymentClient
    {

        public Task<IReadOnlyList<HostPaymentView>> GetInWindowAsync(
            Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostPaymentView>>([]);

        public Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostPaymentView>>([]);

        public Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId viewer, CancellationToken cancellationToken)
            => Task.FromResult<HostPaymentView?>(null);
        public Task<PaymentDto?> GetStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => Task.FromResult<PaymentDto?>(null);
        public Task<IReadOnlyList<HostDebtView>> GetOutstandingInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostDebtView>>([]);

        public Task<IReadOnlyList<HostCreditView>> GetOverSettledAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostCreditView>>([]);

        // #6424
        public Task<bool> HasTerminalRailAsync(Guid tenantId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<HostTerminalChargeResult> StartTerminalChargeAsync(
            Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description,
            string callbackUrlBase, string? returnUrlBase, string? clientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostTerminalRefundResult> StartTerminalRefundAsync(
            Guid tenantId, Guid paymentId, string reason, string callbackUrlBase, string? returnUrlBase, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string?> GetTerminalChargeStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);


        public Task<Guid> RecordOfflineAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string method, string? clientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Guid> RecordCompAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string? clientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RefundManuallyAsync(Guid tenantId, Guid paymentId, string reason, string actorId,
            string providerTransactionReference, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RecordRefundAsync(
            Guid tenantId, Guid orderId, long amountKopecks, string reason, string actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RemindAsync(Guid tenantId, string subjectRef, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId requestedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostSettleRefund> SettleRefundAsync(
            Guid tenantId, Guid paymentId, long? amountKopecks, string reason, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // #5619 — never offers, no-ops on dismiss. A test about PasskeyPrompt itself registers its own fake.
    private sealed class NullPasskeyPromptClient : FlowOS.Web.Account.IPasskeyPromptClient
    {
        public Task<bool> ShouldOfferAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task DismissAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    // #5720 — no link on record, writes no-op. A test about PersonalInfoSettingsBody's social-media-link
    // row registers its own fake.
    private sealed class NullPersonalInfoIdentityClient : FlowOS.Web.Account.IPersonalInfoIdentityClient
    {
        public Task<FlowOS.Web.Account.PersonalInfoSnapshot?> GetSnapshotAsync(Guid userId, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Web.Account.PersonalInfoSnapshot?>(new(null));

        public Task<Microsoft.AspNetCore.Identity.IdentityResult?> SetSocialMediaLinkAsync(
            Guid userId, FlowOS.BuildingBlocks.Domain.Contact.SocialMediaLink? link, CancellationToken cancellationToken)
            => Task.FromResult<Microsoft.AspNetCore.Identity.IdentityResult?>(Microsoft.AspNetCore.Identity.IdentityResult.Success);
    }

    internal sealed class AllowAuthorizationService : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(AuthorizationResult.Success());

        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            string policyName)
            => Task.FromResult(AuthorizationResult.Success());
    }
    // D52-N1 / #9332 — there is no active role, so a test that used to «wear» a facet now says which role the person HOLDS: the account holds
    // exactly that facet's role (Student holds neither creator role) and every other policy stays allowed, as the shared stub answers it.
    // Works at any point before the surface resolves its roles: the permission check reads the holder when it is first asked.
    protected void ViewAs(FlowOS.Web.Components.AppFacet facet) => _viewAs.Facet = facet;

    private readonly ViewAsHolder _viewAs = new();

    private sealed class ViewAsHolder
    {
        public FlowOS.Web.Components.AppFacet? Facet { get; set; }
    }

    private sealed class HoldsOnlyFacetPermissionCheck(FlowOS.Web.Components.AppFacet held) : FlowOS.Web.Security.IClientPermissionCheck
    {
        public Task<bool> IsAuthorizedAsync(System.Security.Claims.ClaimsPrincipal user, string policyName) => Task.FromResult(policyName switch
        {
            FlowOS.Web.Security.AuthorizationPolicies.Practitioner => held == FlowOS.Web.Components.AppFacet.Teacher,
            FlowOS.Web.Security.AuthorizationPolicies.StudioStaff => held == FlowOS.Web.Components.AppFacet.Host,
            _ => true,
        });
    }

    private sealed class NullPlatformTelegramVerificationClient : FlowOS.Web.Telegram.IPlatformTelegramVerificationClient
    {
        public bool IsAvailable => false;

        public Task<FlowOS.Web.Telegram.PlatformPhoneVerificationInvite> IssueAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Telegram.PlatformPhoneVerificationInvite(null));

        public Task<bool> HasActiveBindingAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(false);

        public Task<bool> DisconnectAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(false);
    }

    private sealed class NullSpaceMembershipCoverageClient : FlowOS.Web.Scheduling.ISpaceMembershipCoverageClient
    {
        public Task<bool> CoversAsync(Guid tenantId, Guid slotId, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class NullTelegramConnectClient : FlowOS.Web.Telegram.ITelegramConnectClient
    {
        public Task<FlowOS.Web.Telegram.TelegramConnectionDto> GetAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Telegram.TelegramConnectionDto(false, null));

        public Task<bool> DisconnectAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult(false);

        public Task AdoptAsync(Guid tenantId, Guid actorId, string code, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<bool> HasActivePlatformBindingAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult(false);
    }
    private sealed class NullPlatformMessengerConnectClient : FlowOS.Web.Messenger.IPlatformMessengerConnectClient
    {
        public Task<IReadOnlyList<FlowOS.Modules.Messenger.Application.Queries.PlatformMessengerSurfaceState>> GetAsync(
            Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Modules.Messenger.Application.Queries.PlatformMessengerSurfaceState>>([
                new(FlowOS.Modules.Messenger.Domain.Entities.MessengerSurface.Facebook,
                    FlowOS.Modules.Messenger.Application.Queries.PlatformMessengerConnectionState.NotConnected, null, Available: false),
                new(FlowOS.Modules.Messenger.Domain.Entities.MessengerSurface.Instagram,
                    FlowOS.Modules.Messenger.Application.Queries.PlatformMessengerConnectionState.NotConnected, null, Available: false)]);

        public Task<string> ConnectAsync(Guid actorId, FlowOS.Modules.Messenger.Domain.Entities.MessengerSurface surface, CancellationToken cancellationToken)
            => throw new InvalidOperationException("messenger.platform_page.not_configured");

        public Task DisconnectAsync(Guid actorId, FlowOS.Modules.Messenger.Domain.Entities.MessengerSurface surface, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    private sealed class NullMessengerConnectClient : FlowOS.Web.Messenger.IMessengerConnectClient
    {
        public Task<FlowOS.Web.Messenger.MessengerConnectionDto> GetAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Messenger.MessengerConnectionDto(false, null, null));

        public Task<bool> DisconnectAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult(false);
    }

    private sealed class NullFollowClientBase : FlowOS.Web.Student.IFollowClient
    {
        public Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingStudioAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingStudioAsync(PlatformActorId student, TenantId studio, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> FollowsAnyoneAsync(PlatformActorId follower, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    // #2874 — the providers PaymentsSettingsBody used to hardcode. #6406 — the monobank terminal is OFF, as it
    // is on every stand until the platform holds monobank's integrator id; a suite exercising it enables it.
    private sealed class DefaultPaymentFeatureFlags : FlowOS.Modules.Payments.Application.Registry.IPaymentFeatureFlags
    {
        public bool IsProviderEnabled(PaymentProvider provider) => provider is not PaymentProvider.MonobankTerminal;
    }

    // #3720 — "this studio/practitioner has published nothing", the quiet default. A page's own suite
    // overrides these when it is testing the Сторінки region.
    private sealed class NoPublishedPagesContentClient : FlowOS.Web.ContentHub.IPublicContentClient
    {
        public Task<FlowOS.Modules.ContentHub.Application.Queries.PublicContentPageDto?> GetPublishedPageBySlugAsync(
            string tenantSlug, string slug, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Modules.ContentHub.Application.Queries.PublicContentPageDto?>(null);

        public Task<IReadOnlyList<FlowOS.Web.ContentHub.StudioContentPageLink>> ListPublishedPagesAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.ContentHub.StudioContentPageLink>>([]);
    }

    private sealed class NoPublishedPagesPlatformContentClient : FlowOS.Web.ContentHub.IPublicPlatformContentClient
    {
        public Task<FlowOS.Modules.ContentHub.Application.Queries.PublicContentPageDto?> GetPublishedPageAsync(
            PlatformActorId actorId, string pageSlug, CancellationToken ct)
            => Task.FromResult<FlowOS.Modules.ContentHub.Application.Queries.PublicContentPageDto?>(null);

        public Task<IReadOnlyList<FlowOS.Web.ContentHub.PublicContentPageLink>> ListPublishedPagesAsync(
            PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.ContentHub.PublicContentPageLink>>([]);
    }

    // DEC-260 — the studio's cash switch and refund way; a test reads or sets .Current and sees what was written to it.
    public sealed class FakeTenantPaymentSettingsClient : FlowOS.Web.Payments.ITenantPaymentSettingsClient
    {
        public FlowOS.Modules.Payments.Application.Queries.TenantPaymentSettings Current { get; set; } = FlowOS.Modules.Payments.Application.Queries.TenantPaymentSettings.Default;

        public Task<FlowOS.Modules.Payments.Application.Queries.TenantPaymentSettings> GetAsync(Guid tenantId, CancellationToken cancellationToken) => Task.FromResult(Current);

        public Task SetCashAcceptedAsync(Guid tenantId, bool accepted, CancellationToken cancellationToken)
        {
            Current = Current with { CashAccepted = accepted };
            return Task.CompletedTask;
        }

        public Task SetRefundDestinationAsync(Guid tenantId, FlowOS.Modules.Payments.Domain.ValueObjects.RefundDestination destination, CancellationToken cancellationToken)
        {
            Current = Current with { RefundDestination = destination };
            return Task.CompletedTask;
        }
    }

    // #11745 — a teacher's own payment rules; a test reads or sets .Current and sees what was written to it.
    public sealed class FakePractitionerPaymentRulesClient : FlowOS.Web.Payments.IPractitionerPaymentRulesClient
    {
        public FlowOS.Modules.Payments.Application.Queries.PractitionerPaymentPolicyView Current { get; set; } = FlowOS.Modules.Payments.Application.Queries.PractitionerPaymentPolicyView.NothingSet;

        public int Writes { get; private set; }

        public Task<FlowOS.Modules.Payments.Application.Queries.PractitionerPaymentPolicyView> GetAsync(Guid actorId, CancellationToken cancellationToken) => Task.FromResult(Current);

        public Task SetAsync(Guid actorId, FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy? timing, bool? cashAccepted, CancellationToken cancellationToken)
        {
            Current = new(timing, cashAccepted);
            Writes++;
            return Task.CompletedTask;
        }
    }

    private sealed class NullPaymentProviderConnectionsClient : IPaymentProviderConnectionsClient
    {
        // #4337 — Pro, so this shared default keeps every surface that renders payment settings in the
        // state it had before the gate existed. A test about the LOCKED state says so explicitly.
        public Task<bool> IsProAsync(PaymentsSubject subject, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(PaymentsSubject subject, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PaymentProviderConnectionDto>>([]);

        public Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(PaymentTimingPolicy.Off);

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
            => Task.FromResult(FlowOS.Modules.Payments.Application.Queries.TrialClassPolicyResult.Disabled);

        public Task<PaymentsAdminResult> SetTrialClassPolicyAsync(Guid tenantId, bool enabled, FlowOS.Modules.Payments.Domain.ValueObjects.TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class NullTeacherRentalCancelClient : FlowOS.Web.Leasing.ITeacherRentalCancelClient
    {
        public Task<FlowOS.Web.Leasing.TeacherRentalCancellation?> GetForLeaseAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actor, Guid leaseId, CancellationToken cancellationToken) =>
            Task.FromResult<FlowOS.Web.Leasing.TeacherRentalCancellation?>(null);

        public Task<FlowOS.Web.Leasing.TeacherRentalCancellation?> GetForRequestAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actor, Guid requestId, CancellationToken cancellationToken) =>
            Task.FromResult<FlowOS.Web.Leasing.TeacherRentalCancellation?>(null);

        public Task<bool> CancelAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actor, Guid requestId,
            FlowOS.Web.Leasing.RentalCancellationClassChoice choice, string? meetingLink, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }

    // #5571 — see the registration above: no leases, for anyone, ever — the ordinary studio-owned-everything
    // world every existing test already assumes.
    private sealed class NullHostLeaseClient : FlowOS.Web.Leasing.IHostLeaseClient
    {
        public Task<IReadOnlyList<FlowOS.Web.Leasing.LeaseClassDto>> GetClassesAsync(FlowOS.Web.Leasing.HostLeaseDto lease, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FlowOS.Web.Leasing.LeaseClassDto>>([]);



        public Task<IReadOnlyList<FlowOS.Web.Leasing.HostLeaseDto>> GetForStudioAsync(TenantId studioTenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Leasing.HostLeaseDto>>([]);

        public Task<IReadOnlyList<FlowOS.Web.Leasing.HostLeaseDto>> GetForGranteeAsync(PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Leasing.HostLeaseDto>>([]);

        public Task<IReadOnlyList<FlowOS.Web.Leasing.LeaseCandidate>> GetLeaseCandidatesAsync(TenantId studioTenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Leasing.LeaseCandidate>>([]);

        public Task<FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId> ProposeAsync(TenantId studioTenantId, PlatformActorId granteeActorId, Guid? hallId, DateTimeOffset effectiveFromUtc, DateTimeOffset effectiveToUtc, long rateKopecks, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Leasing.HostLeaseDto> AcceptAsync(TenantId studioTenantId, FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Leasing.HostLeaseDto> DeclineAsync(TenantId studioTenantId, FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Leasing.HostLeaseDto> WithdrawAsync(TenantId studioTenantId, FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Leasing.HostLeaseDto> EndAsync(TenantId studioTenantId, FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId id, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class NullRentChargeClient : FlowOS.Web.Leasing.IRentChargeClient
    {
        public Task<IReadOnlyList<FlowOS.Web.Leasing.RentChargeDto>> GetForLandlordAsync(TenantId landlordTenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Leasing.RentChargeDto>>([]);

        public Task<FlowOS.Web.Leasing.RentLedgerDto> GetLedgerAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Leasing.RentLedgerDto([], [], 0, 0, 2026, 11));

        public Task<IReadOnlyList<FlowOS.Web.Leasing.RentChargeDto>> GetForPractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Leasing.RentChargeDto>>([]);

        public Task<FlowOS.Web.Leasing.RentUseSummary> GetUseForLeaseAsync(TenantId landlordTenantId, FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId leaseId, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Leasing.RentUseSummary(0, 0, 0, 0, 0));

        public Task<FlowOS.Web.Leasing.RentChargeDto> SettleAsync(TenantId landlordTenantId, FlowOS.Modules.Leasing.Domain.RentCharges.RentChargeId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Leasing.RentChargeDto> WaiveAsync(TenantId landlordTenantId, FlowOS.Modules.Leasing.Domain.RentCharges.RentChargeId id, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // #4406 — default for every test that renders StudioSettingsBody/PractitionerSettingsPage without
    // being about the feed itself: always reports not-active, never enabled, so those surfaces render
    // their ordinary not-connected AssistRow and nothing about the new group needs mentioning in an
    // unrelated test. A test about the feed itself registers its own fake (see
    // PublicCalendarFeedSettingsBodyTests.FakePublicCalendarFeedClient).
    private sealed class NullPublicCalendarFeedClient : FlowOS.Web.Feeds.IPublicCalendarFeedClient
    {
        private static readonly FlowOS.Web.Feeds.PublicCalendarFeedStatus NotConnected = new(false, null, null, null);

        public Task<FlowOS.Web.Feeds.PublicCalendarFeedStatus> GetPractitionerStatusAsync(PlatformActorId actorId, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult(NotConnected);

        public Task<FlowOS.Web.Feeds.PublicCalendarFeedResult> EnablePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Feeds.PublicCalendarFeedResult> RegeneratePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Feeds.PublicCalendarFeedResult> DisablePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Feeds.PublicCalendarFeedStatus> GetStudioStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult(NotConnected);

        public Task<FlowOS.Web.Feeds.PublicCalendarFeedResult> EnableStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Feeds.PublicCalendarFeedResult> RegenerateStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Feeds.PublicCalendarFeedResult> DisableStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class NoSignedInUser : Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider
    {
        public override Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new Microsoft.AspNetCore.Components.Authorization.AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));
    }

    private sealed class EmptyConversationsClient : FlowOS.Web.Conversations.IConversationsClient
    {
        public Task<FlowOS.Web.Conversations.ConversationsResult<IReadOnlyList<FlowOS.Web.Conversations.NewChatCandidate>>> ListNewChatCandidatesAsync(
            Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<IReadOnlyList<FlowOS.Web.Conversations.NewChatCandidate>>.Success([]));

        public Task<FlowOS.Web.Conversations.ConversationsResult<FlowOS.Web.Conversations.NewConversationView>> PrepareNewWithSpaceAsync(
            Guid actorId, Guid counterpartSpaceId, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<FlowOS.Web.Conversations.NewConversationView>.NotFound());

        public Task<FlowOS.Web.Conversations.ConversationsResult<FlowOS.Web.Conversations.NewConversationView>> PrepareNewSupportAsync(
            Guid actorId, Guid? actingForSpaceId, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<FlowOS.Web.Conversations.NewConversationView>.NotFound());

        public Task<FlowOS.Web.Conversations.ConversationsResult<Guid>> SendToSupportAsync(
            Guid actorId, Guid? actingForSpaceId, string? text, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<Guid>.NotFound());

        public Task<FlowOS.Web.Conversations.ConversationsResult<Guid>> StartWithSpaceAsync(
            Guid actorId, Guid counterpartSpaceId, string? text, FlowOS.Web.Conversations.ConversationContextRef? context, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<Guid>.NotFound());

        public Task<FlowOS.Web.Conversations.ConversationsResult<FlowOS.Web.Conversations.NewConversationView>> PrepareNewAsync(
            Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<FlowOS.Web.Conversations.NewConversationView>.NotFound());

        public Task<FlowOS.Web.Conversations.ConversationsResult<Guid>> StartAsync(
            Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, string? text, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<Guid>.NotFound());

        public Task<FlowOS.Web.Conversations.ConversationsResult<IReadOnlyList<FlowOS.Web.Conversations.ConversationRow>>> ListAsync(
            Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<IReadOnlyList<FlowOS.Web.Conversations.ConversationRow>>.Success([]));

        public Task<FlowOS.Web.Conversations.ConversationsResult<int>> UnreadAsync(
            Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<int>.Success(0));

        public Task<FlowOS.Web.Conversations.ConversationsResult<FlowOS.Web.Conversations.ConversationThread>> OpenAsync(
            Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? olderThanToken, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<FlowOS.Web.Conversations.ConversationThread>.NotFound());

        public Task<FlowOS.Web.Conversations.ConversationsResult<IReadOnlyList<FlowOS.Web.Conversations.ChatSearchHit>>> SearchAsync(
            Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? text, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<IReadOnlyList<FlowOS.Web.Conversations.ChatSearchHit>>.NotFound());

        public Task<FlowOS.Web.Conversations.ConversationsResult<Guid>> SendAsync(
            Guid actorId, Guid? actingForSpaceId, Guid conversationId, string? text, FlowOS.Web.Conversations.ConversationContextRef? context, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<Guid>.NotFound());

        public Task<FlowOS.Web.Conversations.ConversationsResult<Guid>> ReportAsync(
            Guid actorId, Guid? actingForSpaceId, Guid conversationId, Guid? messageId, FlowOS.Modules.Conversations.Domain.ValueObjects.MessageReportReason reason, string? details, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<Guid>.NotFound());

        public Task<FlowOS.Web.Conversations.ConversationsResult<bool>> SetBlockedAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, bool blocked, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<bool>.NotFound());

        public Task<FlowOS.Web.Conversations.ConversationsResult<bool>> MarkReadAsync(
            Guid actorId, Guid? actingForSpaceId, Guid conversationId, DateTimeOffset readUpTo, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Conversations.ConversationsResult<bool>.NotFound());
    }

    private static string CatalogueDocument()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "config", "disciplines", "taxonomy.json")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, "config", "disciplines", "taxonomy.json");
    }

    private sealed class NullSpaceTaughtDisciplinesClient : FlowOS.Web.Scheduling.ISpaceTaughtDisciplinesClient
    {
        public Task<IReadOnlyList<string>> GetAsync(TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>([]);
    }

    private sealed class NoGuides : FlowOS.Web.Guides.IGuideCatalogue
    {
        public IReadOnlyList<FlowOS.Web.Guides.Guide> All => [];

        public IReadOnlyList<string> Failed => [];

        public FlowOS.Web.Guides.Guide? Find(string slug) => null;
    }

    private sealed class NullClassCatalogueLinks : FlowOS.Web.ClassCatalogue.IClassCatalogueLinks
    {
        public Task<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?> ForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?>(null);

        public Task<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?> GuideForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?>(null);

        public Task<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?>(null);

        public Task<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?> ForDirectionAsync(string directionKey, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?>(null);

        public Task<string?> CityPathAsync(string city, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task<bool> CatalogueExistsAsync(CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class NullClassCataloguePeers : FlowOS.Web.ClassCatalogue.IClassCataloguePeers
    {
        public Task<FlowOS.Web.ClassCatalogue.ClassCataloguePeers?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.ClassCatalogue.ClassCataloguePeers?>(null);
    }

    // #12603 — a teacher's page asks which plans are sold as a gift; by default none, so no key and no tab.
    private sealed class NullTeacherGiftClient : FlowOS.Web.Memberships.ITeacherGiftClient
    {
        public Task<IReadOnlyList<FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipPlanDto>> GetGiftablePlansAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipPlanDto>>([]);

        public Task<FlowOS.Modules.Memberships.Application.Queries.TeacherGiftOrderDto> OrderAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherId, Guid planId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId buyer, string? recipientName, string? wish, CancellationToken cancellationToken, Guid? order = null) =>
            throw new NotSupportedException();

        public Task<FlowOS.Modules.Memberships.Application.Queries.TeacherGiftOrderDto?> GetOrderAsync(Guid orderId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId buyer, CancellationToken cancellationToken) =>
            Task.FromResult<FlowOS.Modules.Memberships.Application.Queries.TeacherGiftOrderDto?>(null);
    }

    private sealed class NullTeacherGiftSalesClient : FlowOS.Web.Memberships.ITeacherGiftSalesClient
    {
        public Task<IReadOnlyList<FlowOS.Web.Memberships.TeacherGiftSaleRow>> GetAwaitingAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FlowOS.Web.Memberships.TeacherGiftSaleRow>>([]);

        public Task<FlowOS.Web.Memberships.TeacherGiftBuyerReach> GetBuyerReachAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherId, Guid buyerId, CancellationToken cancellationToken) =>
            Task.FromResult(FlowOS.Web.Memberships.TeacherGiftBuyerReach.None);

        public Task AcceptAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherId, Guid orderId, FlowOS.Modules.Memberships.Domain.ValueObjects.TeacherSalePaymentMethod method, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<FlowOS.Web.Memberships.TeacherOpenGiftRow>> GetOpenGiftsAsync(PlatformActorId teacherId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FlowOS.Web.Memberships.TeacherOpenGiftRow>>([]);

        public Task RefundGiftAsync(PlatformActorId teacherId, Guid giftId, FlowOS.Modules.Memberships.Domain.ValueObjects.TeacherSalePaymentMethod method, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CancelAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherId, Guid orderId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NullPlanStartClient : FlowOS.Web.LearningPaths.IPlanStartClient
    {
        public Task<IReadOnlyList<FlowOS.Web.LearningPaths.PublicPlanView>> GetPlansAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FlowOS.Web.LearningPaths.PublicPlanView>>([]);

        public Task<Guid> StartAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid planId, PlatformActorId student, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("No plan is offered in this test.");
    }

    private sealed class NullConductedClassesClient : FlowOS.Web.Practitioner.IConductedClassesClient
    {
        public Task<int> CountAsync(Guid actorId, CancellationToken cancellationToken) => Task.FromResult(0);
    }

    private sealed class NoInstagramClient : FlowOS.Web.Messenger.IPractitionerInstagramClient
    {
        public Task<FlowOS.Modules.Messenger.Application.Queries.PractitionerInstagramView?> GetAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Modules.Messenger.Application.Queries.PractitionerInstagramView?>(null);

        public Task<bool> DisconnectAsync(Guid actorId, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    protected sealed class FakeSpaceOwnerGuard(bool isOwner) : FlowOS.Web.Security.ISpaceOwnerGuard
    {
        public Task<bool> IsOwnerOfAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId space, CancellationToken cancellationToken) => Task.FromResult(isOwner);
    }

    private sealed class NoCities : FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference
    {
        public IReadOnlyList<FlowOS.BuildingBlocks.Domain.Catalogue.City> All => [];

        public bool TryGetBySlug(string slug, out FlowOS.BuildingBlocks.Domain.Catalogue.City city)
        {
            city = default!;
            return false;
        }

        public bool TryResolveLocality(string? locality, out FlowOS.BuildingBlocks.Domain.Catalogue.City city)
        {
            city = default!;
            return false;
        }
    }

    private sealed class NoSchedules : FlowOS.Modules.Integrations.Application.PowerSchedule.IPowerScheduleSnapshots
    {
        public FlowOS.Modules.Integrations.Application.PowerSchedule.PowerRegionSchedule? Get(string regionId) => null;

        public void Set(FlowOS.Modules.Integrations.Application.PowerSchedule.PowerRegionSchedule schedule) => throw new NotSupportedException();
    }
}
