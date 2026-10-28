// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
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
            services.AddSingleton(Substitute.For<IScheduleSlotRepository>());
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

    private static Task<HttpResponseMessage> PostRegisterAsync(
        HttpClient client, AccountPhoneKey key, string? fullName, string code, string follow = "")
    {
        var fields = new Dictionary<string, string>
        {
            ["SlotId"] = SlotId.ToString(),
            ["PhoneNumber"] = key.Value,
            ["FullName"] = fullName ?? string.Empty,
            ["Code"] = code,
            ["FollowTeacher"] = follow,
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
