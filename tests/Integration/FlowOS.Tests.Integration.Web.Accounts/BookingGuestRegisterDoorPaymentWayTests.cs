// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Telegram;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #8044 (follow-up to #7408) — the register door's payment-WAY → <c>CreateBookingCommand</c> mapping, exercised end to end against Postgres.
/// <see cref="BookingGuestRegisterDoorTests"/> substitutes a slot lookup that finds no full detail, so every test there returns before the door's
/// booking half — where the way-switch lives. Here the lookup returns a real <see cref="PublicSlotDetail"/>, and the studio's trial policy, the
/// guest's confirmed history and their memberships are real rows, so each branch of the switch is reachable and its result is read off the stored
/// <c>Booking</c> (or off the redirect, for the two ways that end without one).
/// </summary>
/// <remarks>
/// Time: the host's <see cref="TimeProvider"/> is replaced by a clock fixed at <see cref="Anchor"/>, and every instant a test seeds is an offset from
/// it — the class start, the membership window, the prior class and the time its booking was made. So "tomorrow", "today" (the membership day) and
/// "the class has not started" mean the same thing on every run, and no test reads the wall clock.
/// </remarks>
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class BookingGuestRegisterDoorPaymentWayTests : IAsyncLifetime
{
    // One anchor for the class; midday UTC so the studio's calendar day (Europe/Kyiv, UTC+2/+3) is the same date as the UTC one.
    private static readonly DateTimeOffset Anchor = new(2030, 3, 4, 10, 0, 0, TimeSpan.Zero);

    private const string Slug = "way-studio";
    private const string Discipline = "yoga";
    private const long PriceKopecks = 25_000;

    private static int _phoneSeed = 1000;

    private readonly ScenarioWorld _world;
    private readonly CapturingSmsSender _sms = new();
    private readonly TenantId _tenant = TenantId.New();
    private readonly FixedSlotScheduleClient _schedule = new();
    private readonly FixedClock _clock = new(Anchor);
    private readonly GuestDoorWayWebFactory _app;

    private Guid _slotId;

    public BookingGuestRegisterDoorPaymentWayTests(ScenarioWorld world)
    {
        _world = world;
        _app = new GuestDoorWayWebFactory(world.ConnectionString, _schedule, _clock, _sms);
    }

    // A new guest's account is given a student profile (Relationships), and the linked-client lookup reads it for an existing one — a schema the shared
    // scenario world does not migrate. Done once per world: the migration is idempotent and the database is shared by every class in the collection.
    //
    // The class under test is a real group class in the studio's Scheduling schema, not only a PublicSlotDetail: the door asks the format of the slot it
    // books (SlotFormatLookup reads a missing slot as an individual session — fail-closed — which a group-only membership does not cover), so a class
    // that exists only in the double would be refused every membership for a reason that is the harness's, not the door's.
    public async ValueTask InitializeAsync()
    {
        await RelationshipsSchema.EnsureAsync(_world.ConnectionString);

        var start = Anchor.AddDays(2);
        await using var schedulingDb = new SchedulingDbContext(_world.OptionsFor<SchedulingDbContext>());
        var slot = ScheduleSlot.CreateHistoricalFixture(
            _tenant, "Hatha", new TimeRange(start, start.AddHours(1)), capacity: 10, Discipline, hallId: null, priceKopecks: PriceKopecks);
        var slots = new ScheduleSlotRepository(schedulingDb);
        await slots.AddAsync(slot, CancellationToken.None);
        await slots.SaveChangesAsync(CancellationToken.None);

        _slotId = slot.Id.Value;
        _schedule.Detail = new PublicSlotDetail(
            _slotId, "Hatha", start, start.AddHours(1), 10, 10, "Way Studio", _tenant, SlotOwner.Studio(_tenant), PriceKopecks, Discipline);
    }

    // xUnit v3 calls only DisposeAsync on a class that has both, so the host is stopped here: a leaked one keeps draining the shared outbox (#11846).
    public async ValueTask DisposeAsync() => await _app.DisposeAsync();

    // DEC-281 item 2 — «Новини простору» is its own consent, off unless the guest switched it on; a withdrawal by the link works with no session, at once, and twice.
    [Fact]
    public async Task TheNewsConsent_IsStoredOnlyWhenSwitchedOn_AndWithdrawnByTheLinkWithNoSession_Twice()
    {
        await SeedTrialPolicyAsync();
        var withoutKey = NewPhone();
        using (var client = NewClient())
            await PostRegisterAsync(client, withoutKey, "Ada", await SendCodeAsync(client, withoutKey), PaymentChoice.FirstFree);
        Assert.Null((await ClientsOfTheSpaceAsync()).Single().MarketingConsent);

        var key = NewPhone();
        using (var client = NewClient())
            await PostRegisterAsync(client, key, "Bo", await SendCodeAsync(client, key), PaymentChoice.FirstFree, news: "true");
        var consenting = (await ClientsOfTheSpaceAsync()).Single(c => c.MarketingConsent is not null);
        Assert.Equal(FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentChannel.PublicPage, consenting.MarketingConsent!.Channel);

        var link = MarketingConsentWithdrawalLink.Path(_app.Services.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(), _tenant, consenting.Id);
        using var anonymous = _app.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        for (var click = 1; click <= 2; click++)
        {
            var page = await anonymous.GetAsync(link);
            Assert.Equal(System.Net.HttpStatusCode.OK, page.StatusCode);
            Assert.Contains("Готово", await page.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            Assert.Null((await ClientsOfTheSpaceAsync()).Single(c => c.Id == consenting.Id).MarketingConsent);
        }

        var forged = await anonymous.GetAsync("/public/marketing/withdraw/not-a-token");
        Assert.Equal(System.Net.HttpStatusCode.OK, forged.StatusCode);
    }

    private async Task<List<FlowOS.Modules.CRM.Domain.Aggregates.Client>> ClientsOfTheSpaceAsync()
    {
        await using var db = new FlowOS.Modules.CRM.Infrastructure.Persistence.CrmDbContext(_world.OptionsFor<FlowOS.Modules.CRM.Infrastructure.Persistence.CrmDbContext>());
        return await db.Clients.AsNoTracking().Where(c => c.TenantId == _tenant).ToListAsync();
    }

    // DEC-281 — consent by the act of booking at the public page: the platform terms and policy in force, the time, the door.
    [Fact]
    public async Task ABookingAtThePublicPage_StoresThePlatformTermsAndPolicyInForce()
    {
        await SeedTrialPolicyAsync();
        var inForce = await PublishedPlatformLegalDocuments.EnsureAsync(_app.Services);
        var key = NewPhone();
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        await PostRegisterAsync(client, key, fullName: "Ada", code, PaymentChoice.FirstFree);

        var consent = Assert.Single(await BookingsAsync()).Consent!;
        Assert.Equal((inForce.Terms, inForce.Policy, FlowOS.Modules.Booking.Domain.ValueObjects.ConsentChannel.PublicPage), (consent.TermsVersion, consent.PolicyVersion, consent.Channel));
        // #13580 — the account this door created records the same editions.
        await using (var platform = new PlatformDbContext(_world.OptionsFor<PlatformDbContext>()))
        {
            var account = await platform.Users.SingleAsync(u => u.UserName == key.Value);
            Assert.Equal((inForce.Terms, inForce.Policy), (account.AcceptedTermsVersion, account.AcceptedPolicyVersion));
        }
    }

    // «Перше заняття · безкоштовно», the guest has never been to this discipline: the right holds, so the class is booked AS a trial — and a usable
    // membership does not override that explicit pick (owner, 2026-10-18), so none is drawn.
    [Fact]
    public async Task FirstFree_WhenTheTrialRightHolds_BooksATrial()
    {
        await SeedTrialPolicyAsync();
        var key = NewPhone();
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: "Ada", code, PaymentChoice.FirstFree);

        var booking = Assert.Single(await BookingsAsync());
        Assert.Equal($"/s/{Slug}/book/{_slotId}?booked={booking.Id.Value}", response.Headers.Location!.OriginalString);
        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Confirmed, booking.Status);
        Assert.True(booking.IsTrial);
        Assert.False(booking.IsDiscountedTrial);
        Assert.Null(booking.MembershipId);
        Assert.Contains(_app.Logs.Snapshot(), l => l.Contains($"slot {_slotId}", StringComparison.Ordinal)
            && l.Contains("payment way FirstFree, trial True (discounted False), membership False", StringComparison.Ordinal));
    }

    // #11911 — the same person books the same class a second time from a signed-out browser: the number now keys an account that
    // already holds the booking. The redirect must say so; it came back to the bare form with nothing.
    [Fact]
    public async Task ARepeatBooking_OfAClassTheNumberAlreadyHolds_RedirectsWithTheReason()
    {
        await SeedTrialPolicyAsync();
        var key = NewPhone();
        using (var first = NewClient())
        {
            var firstCode = await SendCodeAsync(first, key);
            await PostRegisterAsync(first, key, fullName: "Ada", firstCode, PaymentChoice.FirstFree);
        }

        // The door lets a number have a new code only after the resend wait; the host clock is fixed, so move it.
        _sms.Sent.Clear();
        _clock.Advance(TimeSpan.FromMinutes(10));
        using var again = NewClient();
        var secondCode = await SendCodeAsync(again, key);
        var response = await PostRegisterAsync(again, key, fullName: "Ada", secondCode, PaymentChoice.FirstFree);

        Assert.Single(await BookingsAsync());
        Assert.Equal($"/s/{Slug}/book/{_slotId}?guestError=booking.duplicate_active_booking", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task FirstFree_WithAUsableMembership_StillBooksATrial_AndDrawsNoMembership()
    {
        await SeedTrialPolicyAsync();
        var key = NewPhone();
        var clientId = await GivenAnAccountWithALinkedClientAsync(key);
        await SeedMembershipAsync(clientId);
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        await PostRegisterAsync(client, key, fullName: null, code, PaymentChoice.FirstFree);

        var booking = Assert.Single(await BookingsAsync());
        Assert.True(booking.IsTrial);
        Assert.Null(booking.MembershipId);
    }

    // The right is gone (a confirmed class in this discipline already): nothing is booked and the guest — already signed in by now — lands on the page
    // that shows the full price, flagged ?priceChanged=1 (DEC-240 item 3), instead of being charged it silently.
    [Fact]
    public async Task FirstFree_WhenTheTrialRightIsGone_BooksNothing_AndRedirectsWithPriceChanged()
    {
        await SeedTrialPolicyAsync();
        var key = NewPhone();
        var clientId = await GivenAnAccountWithALinkedClientAsync(key);
        await SeedConfirmedClassInTheDisciplineAsync(clientId);
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: null, code, PaymentChoice.FirstFree);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/s/{Slug}/book/{_slotId}?priceChanged=1", response.Headers.Location!.OriginalString);
        Assert.Empty(await BookingsAsync());
        Assert.True(SignsTheVisitorIn(response));
    }

    // #9277 — a SIGN-IN names no payment way, and the form it came from showed the class's own price. Under a Discounted policy the account has never
    // been to this discipline, so the auto-resolve would book the first-class price: a different charge from the one shown. Nothing is booked; the
    // signed-in page shows that price and asks.
    [Fact]
    public async Task SignIn_UnderADiscountedPolicy_ForANewcomer_BooksNothing_AndRedirectsWithPriceChanged()
    {
        await SeedTrialPolicyAsync(TrialPricingMode.Discounted, discountedPriceKopecks: 10_000);
        var key = NewPhone();
        await GivenAnAccountWithALinkedClientAsync(key);
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: null, code, paymentWay: null);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/s/{Slug}/book/{_slotId}?priceChanged=1", response.Headers.Location!.OriginalString);
        Assert.Empty(await BookingsAsync());
        Assert.True(SignsTheVisitorIn(response));
    }

    // The same sign-in for a student the studio has taught (a class in the discipline) books at the class's own price, as the form showed.
    [Fact]
    public async Task SignIn_UnderADiscountedPolicy_ForAReturningStudent_BooksAtTheFullPrice()
    {
        await SeedTrialPolicyAsync(TrialPricingMode.Discounted, discountedPriceKopecks: 10_000);
        var key = NewPhone();
        var clientId = await GivenAnAccountWithALinkedClientAsync(key);
        await SeedConfirmedClassInTheDisciplineAsync(clientId);
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        await PostRegisterAsync(client, key, fullName: null, code, paymentWay: null);

        var booking = Assert.Single(await BookingsAsync());
        Assert.False(booking.IsTrial);
        Assert.False(booking.IsDiscountedTrial);
    }

    // «Разово» for a guest with no membership: pay per class — NOT a trial, although this studio offers one to this very guest. (The signed-in
    // auto-resolve would have made it a trial; the pick is what decides.)
    [Fact]
    public async Task Single_WithNoMembership_BooksPayPerClass_NotATrial()
    {
        await SeedTrialPolicyAsync();
        var key = NewPhone();
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: "Ada", code, PaymentChoice.Single);

        var booking = Assert.Single(await BookingsAsync());
        Assert.Equal($"/s/{Slug}/book/{_slotId}?booked={booking.Id.Value}", response.Headers.Location!.OriginalString);
        Assert.False(booking.IsTrial);
        Assert.Null(booking.MembershipId);
        // #12199 — «why did she pay the full price» is answered from this line.
        Assert.Contains(_app.Logs.Snapshot(), l => l.Contains($"slot {_slotId}", StringComparison.Ordinal)
            && l.Contains("payment way Single, trial False (discounted False), membership False", StringComparison.Ordinal));
    }

    // The same pick for a member: the membership they already hold covers the class, so they are never charged for what they already paid for.
    [Fact]
    public async Task Single_WithAUsableMembership_IsCoveredByIt()
    {
        await SeedTrialPolicyAsync();
        var key = NewPhone();
        var clientId = await GivenAnAccountWithALinkedClientAsync(key);
        var membershipId = await SeedMembershipAsync(clientId);
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        await PostRegisterAsync(client, key, fullName: null, code, PaymentChoice.Single);

        var booking = Assert.Single(await BookingsAsync());
        Assert.False(booking.IsTrial);
        Assert.Equal(membershipId, booking.MembershipId);
    }

    // «Абонемент» with a membership that is usable today: booked, and it is THAT membership the booking remembers (not a trial, though one is offered).
    [Fact]
    public async Task Membership_WhenOneExists_BooksWithThatMembership()
    {
        await SeedTrialPolicyAsync();
        var key = NewPhone();
        var clientId = await GivenAnAccountWithALinkedClientAsync(key);
        var membershipId = await SeedMembershipAsync(clientId);
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: null, code, PaymentChoice.Membership);

        var booking = Assert.Single(await BookingsAsync());
        Assert.Equal($"/s/{Slug}/book/{_slotId}?booked={booking.Id.Value}", response.Headers.Location!.OriginalString);
        Assert.Equal(membershipId, booking.MembershipId);
        Assert.False(booking.IsTrial);
    }

    // «Абонемент» for a guest with none: no class is booked; the visitor — already signed in — is handed to the studio's plans (/s/{Slug}).
    [Fact]
    public async Task Membership_WhenNoneExists_BooksNothing_AndRedirectsToTheStudiosPlans()
    {
        await SeedTrialPolicyAsync();
        var key = NewPhone();
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: "Ada", code, PaymentChoice.Membership);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/s/{Slug}?sheet=plans&tab=plans&handoff=1", response.Headers.Location!.OriginalString);
        Assert.Empty(await BookingsAsync());
        Assert.True(SignsTheVisitorIn(response));
    }

    // ── the world ────────────────────────────────────────────────────────────────────────────────────

    // The studio offers a free first class to newcomers in each discipline.
    private async Task SeedTrialPolicyAsync(TrialPricingMode mode = TrialPricingMode.Free, long? discountedPriceKopecks = null)
    {
        await using var db = new PaymentsDbContext(_world.OptionsFor<PaymentsDbContext>());
        var policies = new TenantTrialPolicyRepository(db);
        await policies.AddAsync(TenantTrialPolicy.Create(_tenant, enabled: true, mode, discountedPriceKopecks, Anchor), CancellationToken.None);
        await policies.SaveChangesAsync(CancellationToken.None);
    }

    // A phone-keyed account (the door reads it as a SignIn) and the studio's CRM client for it, resolved exactly as the door resolves it — so the
    // client the test seeds a membership or a history for is the client the door then books.
    private async Task<Guid> GivenAnAccountWithALinkedClientAsync(AccountPhoneKey key)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = FlowOSUser.CreatePlatformUser(key);
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        var command = await scope.ServiceProvider.GetRequiredService<ILinkedClientCommandLookup>()
            .ForAsync(_tenant, PlatformActorId.From(user.Id), ClientOrigin.Booking, CancellationToken.None);
        var clientId = await scope.ServiceProvider.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(command, CancellationToken.None);
        return clientId.Value;
    }

    // Valid on the anchor's day (it began ten days before, ends twenty after), with visits left.
    private async Task<Guid> SeedMembershipAsync(Guid clientId)
    {
        await using var db = new MembershipsDbContext(_world.OptionsFor<MembershipsDbContext>());
        var membership = Membership.Create(
            _tenant, new MembershipClientId(clientId), "Абонемент 8", visits: 8,
            validFrom: Anchor.AddDays(-10), validUntil: Anchor.AddDays(20), purchasedAt: Anchor.AddDays(-10));
        var memberships = new MembershipRepository(db);
        await memberships.AddAsync(membership, CancellationToken.None);
        await memberships.SaveChangesAsync(CancellationToken.None);
        return membership.Id.Value;
    }

    // A class in the same discipline a week before the anchor, booked and confirmed a week before that — so this guest is no newcomer to it. The
    // slot is a historical fixture (the one door that takes a past start) and the booking is made at its own `now`, so neither reads the clock.
    private async Task SeedConfirmedClassInTheDisciplineAsync(Guid clientId)
    {
        var priorStart = Anchor.AddDays(-7);
        var bookedAt = Anchor.AddDays(-14);

        await using var schedulingDb = new SchedulingDbContext(_world.OptionsFor<SchedulingDbContext>());
        var slot = ScheduleSlot.CreateHistoricalFixture(
            _tenant, "Hatha (prior)", new TimeRange(priorStart, priorStart.AddHours(1)), capacity: 10, Discipline, hallId: null);
        var slots = new ScheduleSlotRepository(schedulingDb);
        await slots.AddAsync(slot, CancellationToken.None);
        await slots.SaveChangesAsync(CancellationToken.None);

        await using var bookingDb = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var booking = BookingAggregate.Create(
            _tenant, new ClientId(clientId), new SlotId(slot.Id.Value), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, priorStart, bookedAt);
        booking.Confirm(remainingCapacity: 9, duplicateActiveBooking: false, bookedAt);
        var bookings = new BookingRepository(bookingDb);
        await bookings.AddAsync(booking, CancellationToken.None);
        await bookings.SaveChangesAsync(CancellationToken.None);
    }

    // What the door stored for the class under test (the seeded prior class is another slot, so it never counts here).
    private async Task<List<BookingAggregate>> BookingsAsync()
    {
        await using var db = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var slotId = new SlotId(_slotId);
        return await db.Bookings.AsNoTracking().Where(b => b.TenantIdOrNull == _tenant && b.SlotId == slotId).ToListAsync();
    }

    private static bool SignsTheVisitorIn(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
        && cookies.Any(c => c.Contains(".AspNetCore.Identity.Application", StringComparison.Ordinal));

    private static AccountPhoneKey NewPhone() => AccountPhoneKey.Create($"+38067124{Interlocked.Increment(ref _phoneSeed):D4}");

    // DEC-457 (#14021) — a switch left on is recorded apart from one turned on, and is believed only where the switch starts on.
    [Theory]
    [InlineData("left", "UA", FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis.LeftOn)]
    [InlineData("left", "PL", null)]
    [InlineData("left", null, null)]
    [InlineData("true", null, FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis.TurnedOn)]
    [InlineData("", "UA", null)]
    public async Task TheDoorRecordsWhatThePersonDidWithTheNewsSwitch(string posted, string? country, FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis? basis)
    {
        await SeedTrialPolicyAsync();
        var key = NewPhone();
        using var client = NewClient();
        if (country is not null)
            client.DefaultRequestHeaders.Add("CF-IPCountry", country);

        await PostRegisterAsync(client, key, "Ada", await SendCodeAsync(client, key), PaymentChoice.FirstFree, news: posted);

        Assert.Equal(basis, (await ClientsOfTheSpaceAsync()).Single().MarketingConsent?.Basis);
    }

    // Every field is posted, empty rather than omitted, exactly as the page posts them: the form binder 400s a form that omits one.
    private Task<HttpResponseMessage> PostRegisterAsync(
        HttpClient client, AccountPhoneKey key, string? fullName, string code, PaymentChoice? paymentWay, string news = "") =>
        client.PostAsync("/public/book/register", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Slug"] = Slug,
            ["SlotId"] = _slotId.ToString(),
            ["PhoneNumber"] = key.Value,
            ["FullName"] = fullName ?? string.Empty,
            ["Email"] = string.Empty,
            ["Code"] = code,
            ["PaymentWay"] = paymentWay?.ToString() ?? string.Empty,
            ["MarketingNews"] = news,
            ["Note"] = string.Empty,
            ["AdClick"] = string.Empty,
        }));

    private async Task<string> SendCodeAsync(HttpClient client, AccountPhoneKey key)
    {
        var send = await client.PostAsJsonAsync("/public/book/phone-otp/send", new { PhoneNumber = key.Value });
        Assert.Equal(HttpStatusCode.OK, send.StatusCode);

        var message = Assert.Single(_sms.Sent, m => m.To == key.Value);
        var match = Regex.Match(message.Text, @"\d{4,8}");
        Assert.True(match.Success, $"No code found in the message body: {message.Text}");
        return match.Value;
    }

    // The door is IP-partitioned; a fresh address per client keeps the suite from 429-ing itself.
    private HttpClient NewClient()
    {
        var client = _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"198.51.102.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }

    private static int _callerSeed;
}

internal static class RelationshipsSchema
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly HashSet<string> Migrated = [];

    // The history table is pinned to `public`, as RelationshipsInfrastructureExtensions pins it in the host.
    public static async Task EnsureAsync(string connectionString)
    {
        await Gate.WaitAsync();
        try
        {
            if (!Migrated.Add(connectionString))
                return;

            await using var db = new RelationshipsDbContext(
                new DbContextOptionsBuilder<RelationshipsDbContext>()
                    .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
                    .Options);
            await db.Database.MigrateAsync();
        }
        finally
        {
            Gate.Release();
        }
    }
}

// A slot lookup that FINDS the class: a real PublicSlotDetail, so the door gets past the slot lookup into its booking half. Everything else the
// door's host might ask of the schedule client is out of scope here and throws, so a test that starts relying on it fails loudly.
internal sealed class FixedSlotScheduleClient : IPublicScheduleClient
{
    public PublicSlotDetail? Detail { get; set; }

    public Task<PublicSlotLookup> GetSlotDetailAsync(string tenantSlug, Guid slotId, CancellationToken cancellationToken) =>
        Task.FromResult(new PublicSlotLookup(Detail is { } detail && detail.Id == slotId ? detail : null, AlreadyStarted: false));

    public Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial)> GetPublicCalendarAsync(
        string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
        string tenantSlug, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<StudioNapProfile?> GetStudioNapProfileAsync(string tenantSlug, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<string?> GetStudioFeedSubscribeUrlAsync(string tenantSlug, string webhookBaseUrl, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<IReadOnlyList<PublicPractitionerSessionDto>> GetUpcomingClassesByInstructorAsync(
        Guid instructorActorId, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<CatalogSchedule> GetCatalogScheduleAsync(CatalogScheduleRequest request, CancellationToken cancellationToken)
        => throw new NotSupportedException();
}

// Wall-clock reads answer with one instant; timers and timestamps stay the system's.
internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

// The real Postgres host with every module's context at the scenario database, the slot lookup and the clock substituted, and the three outbound
// channels the code door touches captured (the Telegram binding table is not part of the scenario schema, so its repository is the in-memory fake).
internal sealed class GuestDoorWayWebFactory(
    string connectionString, IPublicScheduleClient schedule, TimeProvider clock, CapturingSmsSender sms) : FlowOSWebFactory(connectionString)
{
    // #12199 — the door's log line of the chosen way; ILoggerFactory is replaced whole, as PaymentWebhookEndpointTests explains.
    internal CapturedLogSink Logs { get; } = new();

    protected override void ConfigureContexts(IServiceCollection services)
    {
        RepointEveryRegisteredContext(services);

        services.RemoveAll<ILoggerFactory>();
        services.AddSingleton<ILoggerFactory>(new LoggerFactory([new CapturingLoggerProvider(Logs)]));

        services.RemoveAll<IPublicScheduleClient>();
        services.AddSingleton(schedule);

        services.RemoveAll<TimeProvider>();
        services.AddSingleton(clock);

        services.RemoveAll<ISmsSender>();
        services.AddSingleton<ISmsSender>(sms);

        services.RemoveAll<FlowOS.Modules.Notifications.Application.IEmailSender>();
        services.AddSingleton<FlowOS.Modules.Notifications.Application.IEmailSender>(new CapturingEmailSender());

        services.RemoveAll<IPlatformTelegramBotSender>();
        services.AddSingleton<IPlatformTelegramBotSender>(new CapturingTelegramBotSender { IsConfigured = false });

        services.RemoveAll<IPlatformTelegramBindingRepository>();
        services.AddSingleton<IPlatformTelegramBindingRepository>(new FakePlatformTelegramBindingRepository());
    }
}
