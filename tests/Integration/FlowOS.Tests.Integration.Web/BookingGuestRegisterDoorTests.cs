// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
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
/// BEFORE it verifies the code. It used to ask only after <c>VerifyPhoneVerificationCodeCommand</c> had
/// succeeded, so a number held by another sign-in spent a real code into a refusal. Every test here reads
/// the stored code afterwards: "refused" is only half the claim, "and the code is still good" is the other.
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

    public BookingGuestRegisterDoorTests(BookingPhoneOtpWebFactory factory)
    {
        _factory = factory;
        _factory.Sms.Sent.Clear();
        _factory.Telegram.Sent.Clear();
        _factory.Telegram.IsConfigured = false;

        _app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<IPublicScheduleClient>();
            services.AddSingleton<IPublicScheduleClient>(new NoSlotScheduleClient());
        }));
    }

    public void Dispose() => _app.Dispose();

    // The incident itself: a pre-#5135 account holds the number under an email key.
    [Fact]
    public async Task ANumberHeldByAnEmailKeyedAccount_IsRefusedBeforeTheCodeIsSpent()
    {
        var key = AccountPhoneKey.Create("+380671236001");
        await SeedEmailKeyedAccountHoldingAsync("legacy-6230a@example.com", key, confirmed: false);
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: "Ada Lovelace", code);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("guestError=phone_held_by_another_sign_in", response.Headers.Location!.OriginalString);
        Assert.Null(StoredCode(key).ConsumedAtUtc);
    }

    // #5520's shape: keyed by one account, CONFIRMED by another.
    [Fact]
    public async Task ANumberSplitAcrossTwoAccounts_IsRefusedBeforeTheCodeIsSpent()
    {
        var key = AccountPhoneKey.Create("+380671236002");
        await SeedPhoneKeyedAccountAsync(key);
        await SeedEmailKeyedAccountHoldingAsync("legacy-6230b@example.com", key, confirmed: true);
        using var client = NewClient();
        var code = await SendCodeAsync(client, key);

        var response = await PostRegisterAsync(client, key, fullName: null, code);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("guestError=phone_split_across_accounts", response.Headers.Location!.OriginalString);
        Assert.Null(StoredCode(key).ConsumedAtUtc);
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

    private static Task<HttpResponseMessage> PostRegisterAsync(HttpClient client, AccountPhoneKey key, string? fullName, string code)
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

    private sealed class NoSlotScheduleClient : IPublicScheduleClient
    {
        public Task<PublicSlotLookup> GetSlotDetailAsync(string tenantSlug, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(new PublicSlotLookup(null, AlreadyStarted: false));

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
    }
}
