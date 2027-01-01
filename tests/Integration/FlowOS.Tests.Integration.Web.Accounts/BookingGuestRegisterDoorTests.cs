// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #6230 (flowos-ops#2085) — <c>/public/book/register</c> asks whether the number already has an account
/// BEFORE it verifies the code, to know whether a NAME is needed. DEC-365 (#7378) moved the two REFUSALS that used to follow that question (a number held by
/// an email-keyed account, a number held by two) to AFTER the code, as the main door has always answered — so the tests of those read the stored code
/// afterwards and expect it SPENT; the tests of what is still refused before the code (a blank name) expect it still good.
/// </summary>
/// <remarks>
/// The slot lookup is substituted to return no slot. The door asks it AFTER the standing check and BEFORE
/// verifying, so a redirect to the bare booking page proves the standing check passed without spending the
/// code — and the booking half (Booking/CRM/Scheduling on Postgres) is never reached, which is what keeps
/// this on the in-memory Platform store.
/// </remarks>
public sealed class BookingGuestRegisterDoorTests : IClassFixture<BookingPhoneOtpWebFactory>, IDisposable
{
    private static readonly Guid SlotId = Guid.NewGuid();
    private const string Slug = "demo-studio";

    private readonly BookingPhoneOtpWebFactory _factory;
    private readonly WebApplicationFactory<Program> _app;
    private readonly ToggleScheduleClient _schedule = new();

    public BookingGuestRegisterDoorTests(BookingPhoneOtpWebFactory factory)
    {
        _factory = factory;
        _factory.Sms.Sent.Clear();
        _factory.Telegram.Sent.Clear();
        _factory.Telegram.IsConfigured = false;
        _factory.Email.Sent.Clear();
        _factory.Email.Configured = false;

        _app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<IPublicScheduleClient>();
            services.AddSingleton<IPublicScheduleClient>(_schedule);
        }));
    }

    public void Dispose() => _app.Dispose();

    // DEC-365 (#7378) — the incident (#6230, flowos-ops#2085) ran the other way: the register door refused a held number BEFORE the code was verified, so
    // anyone who typed a number learned that an email account held it. Now the code is spent first — exactly as the main door has always done — and only then
    // does the number's standing decide. These tests need a slot the door can find (the booking half is never reached: every outcome here returns first).
    private HttpClient NewClaimClient(bool mailTransport)
    {
        _factory.Email.Configured = mailTransport;
        _schedule.Bookable = true;
        return NewClient();
    }

    [Fact]
    public async Task ANumberHeldByAnEmailKeyedAccount_SpendsTheCodeFirst_ThenSendsTheClaimLetter_AndNeverSignsAnyoneIn()
    {
        var key = AccountPhoneKey.Create("+380671236001");
        await SeedEmailKeyedAccountHoldingAsync("legacy-6230a@example.com", key, confirmed: false);
        using var client = NewClaimClient(mailTransport: true);
        var code = await SendCodeAsync(client, key);
        _factory.Email.Sent.Clear();

        var response = await PostRegisterAsync(client, key, fullName: null, code);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.Contains("guestError=phone_claim_sent", location);
        Assert.Contains($"guestClaimTo={Uri.EscapeDataString("l•••@example.com")}", location);
        Assert.DoesNotContain("legacy-6230a", location);
        Assert.NotNull(StoredCode(key).ConsumedAtUtc);
        var letter = Assert.Single(_factory.Email.Sent);
        Assert.Equal("legacy-6230a@example.com", letter.To);
        Assert.Contains("/account/phone-claim?token=", letter.Body);
        Assert.DoesNotContain(
            response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            c => c.Contains(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    // With no way to ask the account's owner, the person is not told a letter is on its way: the old refusal, now after the code like every other answer.
    [Fact]
    public async Task ANumberHeldByAnEmailKeyedAccount_WithNoMailTransport_StillRefuses_AfterTheCode()
    {
        var key = AccountPhoneKey.Create("+380671236005");
        await SeedEmailKeyedAccountHoldingAsync("legacy-6230e@example.com", key, confirmed: false);
        using var client = NewClaimClient(mailTransport: false);
        var code = await SendCodeAsync(client, key);
        _factory.Email.Sent.Clear();

        var response = await PostRegisterAsync(client, key, fullName: null, code);

        Assert.Contains("guestError=phone_held_by_another_sign_in", response.Headers.Location!.OriginalString);
        Assert.DoesNotContain("phone_claim_sent", response.Headers.Location!.OriginalString);
        Assert.NotNull(StoredCode(key).ConsumedAtUtc);
        Assert.Empty(_factory.Email.Sent);
    }

    // #5520's shape: keyed by one account, CONFIRMED by another. A letter cannot choose between two accounts, so it refuses — after the code.
    [Fact]
    public async Task ANumberSplitAcrossTwoAccounts_RefusesAfterTheCode_AndSendsNoLetter()
    {
        var key = AccountPhoneKey.Create("+380671236002");
        await SeedPhoneKeyedAccountAsync(key);
        await SeedEmailKeyedAccountHoldingAsync("legacy-6230b@example.com", key, confirmed: true);
        using var client = NewClaimClient(mailTransport: true);
        var code = await SendCodeAsync(client, key);
        _factory.Email.Sent.Clear();

        var response = await PostRegisterAsync(client, key, fullName: null, code);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("guestError=phone_split_across_accounts", response.Headers.Location!.OriginalString);
        Assert.NotNull(StoredCode(key).ConsumedAtUtc);
        Assert.Empty(_factory.Email.Sent);
    }

    // The enumeration point of the whole change, as one comparison: a number held by an email account and a number with no account at all answer the SAME
    // for a visitor who has NOT proved the phone — a wrong code is refused identically, and neither door action spent anything or sent any letter.
    [Fact]
    public async Task BeforeTheCodeIsProved_AHeldNumberAndAFreeNumber_AnswerAWrongCodeIdentically()
    {
        var held = AccountPhoneKey.Create("+380671236006");
        var free = AccountPhoneKey.Create("+380671236007");
        await SeedEmailKeyedAccountHoldingAsync("legacy-6230f@example.com", held, confirmed: false);
        using var client = NewClaimClient(mailTransport: true);
        await SendCodeAsync(client, held);
        await SendCodeAsync(client, free);
        _factory.Email.Sent.Clear();

        var heldResponse = await PostRegisterAsync(client, held, fullName: "Ada", "000000");
        var freeResponse = await PostRegisterAsync(client, free, fullName: "Ada", "000000");

        static string Without(string location, string number) =>
            location.Replace(Uri.EscapeDataString(number), "N", StringComparison.Ordinal);
        Assert.Equal(
            Without(freeResponse.Headers.Location!.OriginalString, free.Value),
            Without(heldResponse.Headers.Location!.OriginalString, held.Value));
        Assert.Empty(_factory.Email.Sent);
    }

    // Control for the split test: an UNCONFIRMED second holder merely claimed the number, so the keyed
    // account's own sign-in proceeds — the same Confirmed gate HandlePhoneDoorConfirm applies.
    // And a sign-in carries no name: before #6230 the door refused it with guest_name_required.
    [Fact]
    public async Task ANumberKeyingAnAccount_IsASignIn_AndNeedsNoName()
    {
        var key = AccountPhoneKey.Create("+380671236003");
        await SeedPhoneKeyedAccountAsync(key);
        await SeedEmailKeyedAccountHoldingAsync("legacy-6230c@example.com", key, confirmed: false);
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: null, code);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/s/{Slug}/book/{SlotId}", response.Headers.Location!.OriginalString);
    }

    // No account at all: creating one needs a name, and only a BLANK one is refused (one word is a complete name,
    // #6901) — refused before the code is spent.
    [Fact]
    public async Task ANewNumber_WithABlankName_IsRefusedBeforeTheCodeIsSpent()
    {
        var key = AccountPhoneKey.Create("+380671236004");
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: "   ", code);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("guestError=booking.guest_name_required", response.Headers.Location!.OriginalString);
        Assert.Null(StoredCode(key).ConsumedAtUtc);
    }

    // #7408 — the OTHER door shape: a NoAccount form posts a chosen PaymentWay ("Single" here), not an empty
    // one. It must BIND (the regression on #8042 was a model-binding 400 on the [FromForm] PaymentWay member)
    // and reach the slot lookup exactly as the empty-way SignIn shape above does — proving both shapes bind.
    // No slot in this harness → the bare booking page, so the code is not spent and the booking half (where
    // the way MAPS to a booking) is not reached; that per-way mapping is BookingGuestRegisterDoorPaymentWayTests (#8044, Postgres).
    [Fact]
    public async Task ANewNumber_WithAName_AndAChosenWay_BindsAndReachesTheSlotLookup()
    {
        var key = AccountPhoneKey.Create("+380671236005");
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: "Ada", code, paymentWay: FlowOS.Web.Booking.PaymentChoice.Single);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.Equal($"/s/{Slug}/book/{SlotId}", location);
        Assert.DoesNotContain("/error/400", location);
        Assert.Null(StoredCode(key).ConsumedAtUtc);
    }

    private static Task<HttpResponseMessage> PostRegisterAsync(
        HttpClient client, AccountPhoneKey key, string? fullName, string code, FlowOS.Web.Booking.PaymentChoice? paymentWay = null)
    {
        var fields = new Dictionary<string, string>
        {
            ["Slug"] = Slug,
            ["SlotId"] = SlotId.ToString(),
            ["PhoneNumber"] = key.Value,
            // Posted empty rather than omitted, exactly as the page's hidden inputs post them: the form
            // binder answers a missing field with 400 before the door runs.
            ["FullName"] = fullName ?? string.Empty,
            ["Email"] = string.Empty,
            ["Code"] = code,
            // #7408 — the page ALWAYS posts PaymentWay: empty for a SignIn (these tests, which carry no way),
            // the enum name for a NoAccount pick. Omitting it 400'd every POST here (CI on #8042). Empty/absent
            // → null → the door's auto-resolve; a value rides to the way-switch.
            ["PaymentWay"] = paymentWay?.ToString() ?? string.Empty,
            ["MarketingNews"] = string.Empty,
            ["Note"] = string.Empty,
            ["AdClick"] = string.Empty,
        };

        return client.PostAsync("/public/book/register", new FormUrlEncodedContent(fields));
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

    // The pre-#5135 legacy shape, reached by editing — same helper shape as AccountKeyPhoneChangeEndpointTests.
    private async Task SeedEmailKeyedAccountHoldingAsync(string email, AccountPhoneKey key, bool confirmed)
    {
        using var scope = _app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create($"+380509{Interlocked.Increment(ref _seedPhone):D6}"), email);
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        user.UserName = email;
        user.NormalizedUserName = email.ToUpperInvariant();
        user.PhoneNumber = key.Value;
        user.PhoneNumberConfirmed = confirmed;
        var updated = await users.UpdateAsync(user);
        Assert.True(updated.Succeeded, string.Join("|", updated.Errors.Select(e => e.Description)));
    }

    // Both doors are IP-partitioned; a fresh address per client keeps the suite from 429-ing itself.
    private HttpClient NewClient()
    {
        var client = _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"198.51.100.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }

    private static int _callerSeed;
    private static int _seedPhone = 100000;

    // NO slot by default — the door then redirects to the bare booking page right after the standing and name checks, which is how most tests here prove a
    // check passed without reaching the booking half (Postgres). A claim test sets Bookable: a slot the door can find, enough to get PAST the slot lookup to the
    // code and the number's standing; every outcome of those tests returns before the booking is made.
    private sealed class ToggleScheduleClient : IPublicScheduleClient
    {
        public bool Bookable { get; set; }

        public Task<PublicSlotLookup> GetSlotDetailAsync(string tenantSlug, Guid slotId, CancellationToken cancellationToken)
        {
            if (!Bookable)
                return Task.FromResult(new PublicSlotLookup(null, AlreadyStarted: false));

            var tenant = new TenantId(Guid.NewGuid());
            var start = DateTimeOffset.UtcNow.AddDays(2);
            return Task.FromResult(new PublicSlotLookup(
                new PublicSlotDetail(slotId, "Hatha", start, start.AddHours(1), 10, 5, "Demo Studio", tenant, SlotOwner.Studio(tenant), 0, "yoga"),
                AlreadyStarted: false));
        }

        public Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial)> GetPublicCalendarAsync(
            string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudioNapProfile?> GetStudioNapProfileAsync(string tenantSlug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string?> GetStudioFeedSubscribeUrlAsync(
            string tenantSlug, string webhookBaseUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<PublicPractitionerSessionDto>> GetUpcomingClassesByInstructorAsync(
            Guid instructorActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CatalogSchedule> GetCatalogScheduleAsync(CatalogScheduleRequest request, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
