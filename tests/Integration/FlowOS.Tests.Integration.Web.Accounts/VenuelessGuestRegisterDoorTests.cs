// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Hiding;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #7319 layer 3c-2 (board <c>EventBook</c>, D52-S12) — <c>/public/events/book/register</c>, the guest's door for a class with no studio. It is the
/// studio door's twin (<see cref="BookingGuestRegisterDoorTests"/>) and shares its guards, so these tests prove the SAME order on this door: a blank
/// name is refused before the code is spent, a number that keys an account is a sign-in that needs no name, a wrong code answers identically for a held
/// and a free number, and the form binds with the follow switch on and off.
/// </summary>
/// <remarks>
/// No slot is found (the repository is substituted to return none), so the door redirects to the bare booking page right after the checks above —
/// which proves each check passed without reaching the booking half (Postgres). The booking itself and the follow are asserted against a live
/// database in the PR's own run.
/// </remarks>
public sealed class VenuelessGuestRegisterDoorTests : IClassFixture<BookingPhoneOtpWebFactory>, IDisposable
{
    private static readonly Guid SlotId = Guid.NewGuid();

    private readonly BookingPhoneOtpWebFactory _factory;
    private readonly WebApplicationFactory<Program> _app;
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
    private readonly IEdgeRepository _edges = Substitute.For<IEdgeRepository>();
    private readonly IEventDetailClient _events = Substitute.For<IEventDetailClient>();

    public VenuelessGuestRegisterDoorTests(BookingPhoneOtpWebFactory factory)
    {
        _factory = factory;
        _factory.Sms.Sent.Clear();
        _factory.Telegram.Sent.Clear();
        _factory.Telegram.IsConfigured = false;
        _factory.Email.Sent.Clear();
        _factory.Email.Configured = false;

        _app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<IScheduleSlotRepository>();
            services.AddSingleton(_slots);
            services.RemoveAll<IBookingRepository>();
            services.AddSingleton(_bookings);
            services.RemoveAll<IEdgeRepository>();
            services.AddSingleton(_edges);
            services.RemoveAll<IEventDetailClient>();
            services.AddSingleton(_events);
            // The editions in force live in a database this host does not have; with none the booking records no consent.
            services.RemoveAll<IPlatformConsentResolver>();
            services.AddSingleton(Substitute.For<IPlatformConsentResolver>());
            services.RemoveAll<ISlotHidingGate>();
            services.AddSingleton(Substitute.For<ISlotHidingGate>());
        }));
    }

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task ANewNumber_WithABlankName_IsRefusedBeforeTheCodeIsSpent()
    {
        var key = AccountPhoneKey.Create("+380671237001");
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: "   ", code);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("guestError=booking.guest_name_required", response.Headers.Location!.OriginalString);
        Assert.StartsWith($"/events/{SlotId}/book?", response.Headers.Location.OriginalString);
        Assert.Null(StoredCode(key).ConsumedAtUtc);
    }

    // DEC-457 item 3 — what a refusal carries back to the form: off stays off, the person's own yes stays theirs.
    [Theory]
    [InlineData("", "off")]
    [InlineData("left", "left")]
    [InlineData("true", "true")]
    public async Task ARefusal_CarriesTheNewsSwitchBackToTheForm(string posted, string carried)
    {
        var key = AccountPhoneKey.Create("+380671237001");
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: "   ", code, posted);

        Assert.EndsWith($"&guestNews={carried}", response.Headers.Location!.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANumberKeyingAnAccount_IsASignIn_AndNeedsNoName()
    {
        var key = AccountPhoneKey.Create("+380671237002");
        await SeedPhoneKeyedAccountAsync(key);
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: null, code);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/events/{SlotId}/book", response.Headers.Location!.OriginalString);
    }

    // The form binds whether the follow switch is on or off — the page posts the member in both shapes (the binder 400s a form that omits one).
    [Theory]
    [InlineData("true")]
    [InlineData("")]
    public async Task TheForm_BindsWithTheFollowSwitchOnAndOff_AndReachesTheSlotLookup(string follow)
    {
        var key = AccountPhoneKey.Create("+380671237003");
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: "Ada", code, follow);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/events/{SlotId}/book", response.Headers.Location!.OriginalString);
        Assert.DoesNotContain("/error/400", response.Headers.Location.OriginalString);
        Assert.Null(StoredCode(key).ConsumedAtUtc);
    }

    // The enumeration point, as one comparison (the studio door's own): a wrong code answers identically for a number that keys an account and one that
    // does not, so the door tells nobody who has not proved the phone anything about its owner.
    [Fact]
    public async Task AWrongCode_AnswersAKeyedAndAFreeNumberIdentically()
    {
        var keyed = AccountPhoneKey.Create("+380671237004");
        var free = AccountPhoneKey.Create("+380671237005");
        await SeedPhoneKeyedAccountAsync(keyed);
        using var client = NewClient();

        // No slot is found here, so both answer with the bare page; the comparison that matters is that they answer the SAME.
        var keyedResponse = await PostRegisterAsync(client, keyed, fullName: "Ada", "000000");
        var freeResponse = await PostRegisterAsync(client, free, fullName: "Ada", "000000");

        static string Without(string location, string number) =>
            location.Replace(Uri.EscapeDataString(number), "N", StringComparison.Ordinal);
        Assert.Equal(
            Without(freeResponse.Headers.Location!.OriginalString, free.Value),
            Without(keyedResponse.Headers.Location!.OriginalString, keyed.Value));
    }

    [Fact]
    public async Task ANumberThatIsNoNumber_IsRefusedFirst_BeforeAnyCodeOrLookup()
    {
        using var client = NewClient();

        var response = await PostRawAsync(client, "12", fullName: "Ada", "123456");

        Assert.Contains("guestError=account.phone_key_invalid", response.Headers.Location!.OriginalString);
        Assert.StartsWith($"/events/{SlotId}/book?", response.Headers.Location.OriginalString);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ABlankCode_IsRefused_AndSpendsNothing(string code)
    {
        var key = AccountPhoneKey.Create("+380671237010");
        using var client = NewClient();
        await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: "Ada", code);

        Assert.Contains("guestError=otp_code_required", response.Headers.Location!.OriginalString);
        Assert.Null(StoredCode(key).ConsumedAtUtc);
    }

    // The standing lookup is the enumeration point, so its budget is per client address and shared with the booking page's own circuit (#6246): the second ask from one
    // address is refused before anything is read. The limit is lowered to one for this host only; the first ask, from the same address, goes through.
    [Fact]
    public async Task TheSecondAskFromOneAddress_IsRefusedWhenTheStandingBudgetIsOne()
    {
        using var limited = _factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("RateLimiting:BookingPhoneStandingLookup:PermitLimit", "1");
            b.ConfigureTestServices(services =>
            {
                services.RemoveAll<IScheduleSlotRepository>();
                services.AddSingleton(_slots);
            });
        });
        using var client = limited.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"198.51.102.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        var key = AccountPhoneKey.Create("+380671237011");

        var first = await PostRegisterAsync(client, key, fullName: "Ada", "000000");
        var second = await PostRegisterAsync(client, key, fullName: "Ada", "000000");

        Assert.DoesNotContain("guest_rate_limited", first.Headers.Location!.OriginalString);
        Assert.Contains("guestError=guest_rate_limited", second.Headers.Location!.OriginalString);
    }

    // A slot the door can find gets it PAST the slot lookup to the code and the number's standing; every outcome below returns before the booking is made (which needs Postgres).
    [Fact]
    public async Task AWrongCode_ForABookableClass_IsRefusedWithTheAttemptsLeft_AndIsNotSpent()
    {
        var key = AccountPhoneKey.Create("+380671237012");
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(ABookableVenuelessSlot());
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);
        var wrong = code == "000000" ? "111111" : "000000";

        var response = await PostRegisterAsync(client, key, fullName: "Ada", wrong);

        var location = response.Headers.Location!.OriginalString;
        Assert.Contains("guestError=", location);
        Assert.Contains("guestAttemptsLeft=", location);
        Assert.DoesNotContain("guestError=booking.guest_name_required", location);
        Assert.Null(StoredCode(key).ConsumedAtUtc);
    }

    [Fact]
    public async Task ANumberHeldByAnEmailKeyedAccount_SpendsTheCode_ThenSendsTheClaimLetter_AndSignsNobodyIn()
    {
        var key = AccountPhoneKey.Create("+380671237013");
        await SeedEmailKeyedAccountHoldingAsync("legacy-11308a@example.com", key, confirmed: false);
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(ABookableVenuelessSlot());
        _factory.Email.Configured = true;
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);
        _factory.Email.Sent.Clear();

        var response = await PostRegisterAsync(client, key, fullName: null, code);

        var location = response.Headers.Location!.OriginalString;
        Assert.Contains("guestError=phone_claim_sent", location);
        Assert.Contains($"guestClaimTo={Uri.EscapeDataString("l•••@example.com")}", location);
        Assert.DoesNotContain("legacy-11308a", location);
        Assert.NotNull(StoredCode(key).ConsumedAtUtc);
        var letter = Assert.Single(_factory.Email.Sent);
        Assert.Equal("legacy-11308a@example.com", letter.To);
        Assert.Contains("/account/phone-claim?token=", letter.Body);
        Assert.DoesNotContain(
            response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            c => c.Contains(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    // With no way to ask the account's owner the person is not told a letter is on its way: the plain refusal, after the code like every other answer.
    [Fact]
    public async Task ANumberHeldByAnEmailKeyedAccount_WithNoMailTransport_StillRefuses_AfterTheCode()
    {
        var key = AccountPhoneKey.Create("+380671237014");
        await SeedEmailKeyedAccountHoldingAsync("legacy-11308b@example.com", key, confirmed: false);
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(ABookableVenuelessSlot());
        _factory.Email.Configured = false;
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);
        _factory.Email.Sent.Clear();

        var response = await PostRegisterAsync(client, key, fullName: null, code);

        var location = response.Headers.Location!.OriginalString;
        Assert.Contains("guestError=phone_held_by_another_sign_in", location);
        Assert.DoesNotContain("phone_claim_sent", location);
        Assert.NotNull(StoredCode(key).ConsumedAtUtc);
        Assert.Empty(_factory.Email.Sent);
    }

    // The shape of #5520: keyed by one account, CONFIRMED by another. A letter cannot choose between two accounts, so the door refuses — after the code.
    [Fact]
    public async Task ANumberSplitAcrossTwoAccounts_RefusesAfterTheCode_AndSendsNoLetter()
    {
        var key = AccountPhoneKey.Create("+380671237015");
        await SeedPhoneKeyedAccountAsync(key);
        await SeedEmailKeyedAccountHoldingAsync("legacy-11308c@example.com", key, confirmed: true);
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(ABookableVenuelessSlot());
        _factory.Email.Configured = true;
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);
        _factory.Email.Sent.Clear();

        var response = await PostRegisterAsync(client, key, fullName: null, code);

        Assert.Contains("guestError=phone_split_across_accounts", response.Headers.Location!.OriginalString);
        Assert.NotNull(StoredCode(key).ConsumedAtUtc);
        Assert.Empty(_factory.Email.Sent);
    }

    // A class that is not open for booking (not there, still a draft, begun) is the bare booking page whatever the form says — the check that sends a stale tab back to the page.
    [Fact]
    public async Task AClassNotOpenForBooking_IsTheBareBookingPage_AndSpendsNothing()
    {
        var key = AccountPhoneKey.Create("+380671237016");
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(ANotBookableVenuelessSlot());
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: "Ada", code);

        Assert.Equal($"/events/{SlotId}/book", response.Headers.Location!.OriginalString);
        Assert.Null(StoredCode(key).ConsumedAtUtc);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATeachersOwnClass_IsBookedWithTheNewsOn_AndTheOwnerIsFollowedUnlessTheyBlockedTheGuest(bool blocked)
    {
        var key = AccountPhoneKey.Create(blocked ? "+380671237015" : "+380671237014");
        var slot = ABookableVenuelessSlot();
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(slot);
        _bookings.ExecuteUnderSlotCapacityLockAsync(
                Arg.Any<SlotId>(), Arg.Any<Func<CancellationToken, Task<VenuelessBookingDto>>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<CancellationToken, Task<VenuelessBookingDto>>>()(CancellationToken.None));
        // No separate leader is named: the class is the teacher's own.
        _events.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new EventDetailViewModel(
                slot.Id.Value, "Park yoga", slot.TimeRange!.Value.StartUtc, slot.TimeRange.Value.EndUtc, StudioName: string.Empty, TenantId: null,
                InstructorDisplayName: "Teacher", InstructorActorId: null, Capacity: 5, Booked: 0, Status: "BookingOpen", HallName: null,
                PriceKopecks: null, OwnerActorId: slot.Owner.Id));
        var block = blocked ? FollowBlock.Open(new PlatformActorId(slot.Owner.Id), new PlatformActorId(Guid.NewGuid())) : null;
        _edges.FindFollowBlockAsync(Arg.Any<PlatformActorId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(block);
        // A number that already has an account: a new one would need the facet store too, which is not what is asked here.
        await SeedPhoneKeyedAccountAsync(key);
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: string.Empty, code, follow: "true");

        var location = response.Headers.Location!.OriginalString;
        Assert.Contains("booked=", location);
        Assert.DoesNotContain("guestError", location);
        await _edges.Received(blocked ? 0 : 1).AddFollowAsync(Arg.Is<FollowEdge>(e => e.FollowedId == slot.Owner.Id && !e.LeftOn), Arg.Any<CancellationToken>());
    }

    // #14115 — a guest who came by a marked link: the booking, not only the new account, says which one. The cookie is the one attribution.js writes.
    [Theory]
    [InlineData("link", "+380671237021")]
    [InlineData("instagram", "+380671237022")]
    [InlineData("story", "+380671237023")]
    public async Task AGuestWhoCameByAMarkedLink_IsBookedWithItsMark(string mark, string phone)
    {
        var key = AccountPhoneKey.Create(phone);
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(ABookableVenuelessSlot());
        _bookings.ExecuteUnderSlotCapacityLockAsync(
                Arg.Any<SlotId>(), Arg.Any<Func<CancellationToken, Task<VenuelessBookingDto>>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<CancellationToken, Task<VenuelessBookingDto>>>()(CancellationToken.None));
        await SeedPhoneKeyedAccountAsync(key);
        using var client = NewClient();
        client.DefaultRequestHeaders.Add("Cookie", "flowos-attribution=" + Uri.EscapeDataString(
            System.Text.Json.JsonSerializer.Serialize(new { utmSource = mark, utmMedium = "flowos", last = new { utmSource = mark, utmMedium = "flowos" } })));
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: string.Empty, code);

        Assert.Contains("booked=", response.Headers.Location!.OriginalString);
        var stored = Assert.Single(_bookings.ReceivedCalls().SelectMany(c => c.GetArguments()).OfType<FlowOS.Modules.Booking.Domain.Entities.Booking>().Distinct());
        Assert.Equal(mark, stored.Attribution?.UtmSource);
        Assert.Equal(mark, stored.LastTouch?.UtmSource);
    }

    // A class led by a practitioner with no studio, far enough ahead to be bookable whatever the clock reads (Create refuses a start in the past).
    private static ScheduleSlot ABookableVenuelessSlot()
    {
        var start = new DateTimeOffset(2100, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.Create(
            tenantId: null, "Park yoga", new TimeRange(start, start.AddHours(1)),
            capacity: 5, discipline: "hatha-yoga", hallId: null, location: "Park",
            ownedBy: SlotOwner.Practitioner(new PlatformActorId(Guid.NewGuid())));
        slot.OpenBooking();
        return slot;
    }

    // Still a draft: Create starts every slot there and only OpenBooking makes it bookable.
    private static ScheduleSlot ANotBookableVenuelessSlot()
    {
        var start = new DateTimeOffset(2100, 6, 1, 10, 0, 0, TimeSpan.Zero);
        return ScheduleSlot.Create(
            tenantId: null, "Park yoga", new TimeRange(start, start.AddHours(1)),
            capacity: 5, discipline: "hatha-yoga", hallId: null, location: "Park",
            ownedBy: SlotOwner.Practitioner(new PlatformActorId(Guid.NewGuid())));
    }

    // The pre-#5135 legacy shape, reached by editing — the same helper as the studio door's.
    private async Task SeedEmailKeyedAccountHoldingAsync(string email, AccountPhoneKey key, bool confirmed)
    {
        using var scope = _app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        user.UserName = email;
        user.NormalizedUserName = email.ToUpperInvariant();
        user.PhoneNumber = key.Value;
        user.PhoneNumberConfirmed = confirmed;
        var updated = await users.UpdateAsync(user);
        Assert.True(updated.Succeeded, string.Join("|", updated.Errors.Select(e => e.Description)));
    }

    private static Task<HttpResponseMessage> PostRegisterAsync(
        HttpClient client, AccountPhoneKey key, string? fullName, string code, string follow = "") =>
        PostRawAsync(client, key.Value, fullName, code, follow);

    private static Task<HttpResponseMessage> PostRawAsync(
        HttpClient client, string phoneNumber, string? fullName, string code, string follow = "")
    {
        var fields = new Dictionary<string, string>
        {
            ["SlotId"] = SlotId.ToString(),
            ["PhoneNumber"] = phoneNumber,
            ["FullName"] = fullName ?? string.Empty,
            ["Code"] = code,
            ["FollowTeacher"] = follow,
            ["AdClick"] = string.Empty,
        };

        return client.PostAsync("/public/events/book/register", new FormUrlEncodedContent(fields));
    }

    private async Task<string> SendCodeAsync(HttpClient client, AccountPhoneKey key)
    {
        var send = await client.PostAsJsonAsync("/public/book/phone-otp/send", new { PhoneNumber = key.Value });
        Assert.Equal(HttpStatusCode.OK, send.StatusCode);

        var message = Assert.Single(_factory.Sms.Sent, m => m.To == key.Value);
        var match = Regex.Match(message.Text, @"\d{4,8}");
        Assert.True(match.Success, $"No code found in the message body: {message.Text}");
        return match.Value;
    }

    private PhoneVerificationCode StoredCode(AccountPhoneKey key)
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        return Assert.Single(db.PhoneVerificationCodes.AsNoTracking().AsEnumerable(), c => c.Phone.Value == key.Value);
    }

    private async Task SeedPhoneKeyedAccountAsync(AccountPhoneKey key)
    {
        using var scope = _app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var created = await users.CreateAsync(FlowOSUser.CreatePlatformUser(key));
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
    }

    // The door is IP-partitioned; a fresh address per client keeps the suite from 429-ing itself.
    private HttpClient NewClient()
    {
        var client = _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"198.51.101.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }

    private static int _callerSeed;
}
