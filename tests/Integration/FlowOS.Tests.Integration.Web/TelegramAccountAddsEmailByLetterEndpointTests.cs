// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// DEC-432 ruling B (owner, 2026-12-04, #12166) — an account keyed by Telegram, with no password and no confirmed address, adds an e-mail by a code
/// in a letter to the NEW address: no SMS, no number, no password first. The control for every refusal is the success test: the same account
/// and address go through once the right code comes back. The letter is captured at the mailer port; no mail leaves.
/// </summary>
public sealed class TelegramAccountAddsEmailByLetterEndpointTests : IClassFixture<AccountKeyPhoneChangeWebFactory>, IDisposable
{
    private const string NewEmail = "tg-added@flowos.local";
    private const string PendingCookie = "flowos_pending_email_change";

    private static int _sourceIpCounter;
    private static long _telegramIdCounter = 7_100_000_000;

    private readonly string _sourceIp = $"198.51.100.{Interlocked.Increment(ref _sourceIpCounter) % 250 + 1}";
    private readonly CapturingEmailAddCodeMailer _mailer = new();
    private readonly SteppingClock _clock = new(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));
    private readonly AccountKeyPhoneChangeWebFactory _base;
    private readonly WebApplicationFactory<Program> _factory;

    public TelegramAccountAddsEmailByLetterEndpointTests(AccountKeyPhoneChangeWebFactory factory)
    {
        factory.Sms.Sent.Clear();
        _base = factory.ResetPlatformStore();
        _factory = _base.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailAddCodeMailer>();
            services.AddSingleton<IEmailAddCodeMailer>(_mailer);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(_clock);
        }));
    }

    [Fact]
    public async Task SendThenConfirm_AddsTheAddress_Confirmed_WithNoSms()
    {
        var userId = await SeedTelegramAccountAsync();
        using var client = NewClient();

        var send = await PostAsync(client, userId, "/account/change-email", [("Email", NewEmail)], cookie: null);

        Assert.Contains("phase=email-letter-code", send.Headers.Location!.OriginalString);
        var letter = Assert.Single(_mailer.Sent);
        Assert.Equal(NewEmail, letter.Email);
        Assert.Empty(_base.Sms.Sent);
        Assert.Null((await UserAsync(userId)).Email);   // not yet: the code has not come back
        var cookie = ExtractCookie(send, PendingCookie);
        Assert.NotNull(cookie);

        var confirm = await PostAsync(client, userId, "/account/change-email/confirm", [("Code", letter.Code)], cookie);

        Assert.Contains("ok=email_added", confirm.Headers.Location!.OriginalString);
        var user = await UserAsync(userId);
        Assert.Equal(NewEmail, user.Email);
        Assert.True(user.EmailConfirmed);
        Assert.Equal(AccountKeyKind.Telegram, user.KeyKind);   // the key is untouched: the address is an addition, not a new key
    }

    [Fact]
    public async Task Confirm_WithAWrongCode_LeavesTheAccountWithoutAnAddress()
    {
        var userId = await SeedTelegramAccountAsync();
        using var client = NewClient();
        var send = await PostAsync(client, userId, "/account/change-email", [("Email", NewEmail)], cookie: null);
        var real = Assert.Single(_mailer.Sent).Code;

        var confirm = await PostAsync(client, userId, "/account/change-email/confirm",
            [("Code", real == "000000" ? "111111" : "000000")], ExtractCookie(send, PendingCookie));

        Assert.Contains("phase=email-letter-code", confirm.Headers.Location!.OriginalString);
        Assert.Contains("error=otp_incorrect", confirm.Headers.Location!.OriginalString);
        Assert.Null((await UserAsync(userId)).Email);
    }

    // A code proves the address it was sent to and no other: the code of the first letter does not confirm the second address.
    [Fact]
    public async Task Confirm_WithTheCodeOfAnEarlierAddress_IsRefused()
    {
        var userId = await SeedTelegramAccountAsync();
        using var client = NewClient();
        await PostAsync(client, userId, "/account/change-email", [("Email", "first@flowos.local")], cookie: null);
        var firstCode = Assert.Single(_mailer.Sent).Code;
        var second = await PostAsync(client, userId, "/account/change-email", [("Email", NewEmail)], cookie: null);
        Assert.NotEqual(firstCode, _mailer.Sent[1].Code);

        var confirm = await PostAsync(client, userId, "/account/change-email/confirm",
            [("Code", firstCode)], ExtractCookie(second, PendingCookie));

        Assert.Contains("error=otp_incorrect", confirm.Headers.Location!.OriginalString);
        Assert.Null((await UserAsync(userId)).Email);
    }

    [Fact]
    public async Task Send_WhenTheAddressBelongsToAnotherAccount_IsRefused_AndSendsNoLetter()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var holder = FlowOSUser.CreateEmailKeyedUser(NewEmail);
            Assert.True((await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().CreateAsync(holder)).Succeeded);
        }

        var userId = await SeedTelegramAccountAsync();
        using var client = NewClient();

        var send = await PostAsync(client, userId, "/account/change-email", [("Email", NewEmail)], cookie: null);

        Assert.Contains("error=email_taken", send.Headers.Location!.OriginalString);
        Assert.Empty(_mailer.Sent);
    }

    [Fact]
    public async Task Send_WhenTheLetterCannotLeave_StaysOnTheAddressStep_AndSetsNoPendingCookie()
    {
        _mailer.Delivers = false;
        var userId = await SeedTelegramAccountAsync();
        using var client = NewClient();

        var send = await PostAsync(client, userId, "/account/change-email", [("Email", NewEmail)], cookie: null);

        var location = send.Headers.Location!.OriginalString;
        Assert.Contains("error=email_code_send_failed", location);
        Assert.DoesNotContain("phase=", location);
        Assert.Null(ExtractCookie(send, PendingCookie));
    }

    [Fact]
    public async Task Confirm_WithNoPendingCookie_IsRefused_AndChangesNothing()
    {
        var userId = await SeedTelegramAccountAsync();
        using var client = NewClient();

        var confirm = await PostAsync(client, userId, "/account/change-email/confirm", [("Code", "123456")], cookie: null);

        Assert.Contains("error=email_change_session_expired", confirm.Headers.Location!.OriginalString);
        Assert.Null((await UserAsync(userId)).Email);
    }

    // The countdown on the sheet is a sighted aid; the floor is held here. Too soon sends nothing; after the interval a second letter leaves.
    [Fact]
    public async Task Resend_TooSoonSendsNothing_AndAfterTheIntervalSendsASecondLetter()
    {
        var userId = await SeedTelegramAccountAsync();
        using var client = NewClient();
        var send = await PostAsync(client, userId, "/account/change-email", [("Email", NewEmail)], cookie: null);
        var cookies = string.Join("; ", ExtractCookie(send, PendingCookie), ExtractCookie(send, CodeStepEmailCookie.CookieName));

        var early = await PostAsync(client, userId, "/account/change-email/resend-code", [], cookies);

        Assert.Contains("phase=email-letter-code", early.Headers.Location!.OriginalString);
        Assert.Single(_mailer.Sent);

        _clock.Advance(CodeStepEmailCookie.ResendAfter + TimeSpan.FromSeconds(1));
        var later = await PostAsync(client, userId, "/account/change-email/resend-code", [], cookies);

        Assert.Contains("phase=email-letter-code", later.Headers.Location!.OriginalString);
        Assert.Equal(2, _mailer.Sent.Count);
        Assert.All(_mailer.Sent, l => Assert.Equal(NewEmail, l.Email));
    }

    // Ruling B ADDS an address. One already confirmed is the reserve way back in (DEC-120), so replacing it stays behind the SMS code or the
    // password: with neither, this account is refused as before and no letter leaves.
    [Fact]
    public async Task Send_WhenTheAccountAlreadyHasAConfirmedAddress_KeepsTheOldRule_AndSendsNoLetter()
    {
        var userId = await SeedTelegramAccountAsync(confirmedEmail: "kept@flowos.local");
        using var client = NewClient();

        var send = await PostAsync(client, userId, "/account/change-email", [("Email", NewEmail)], cookie: null);

        Assert.Contains("error=email_password_required", send.Headers.Location!.OriginalString);
        Assert.Empty(_mailer.Sent);
        Assert.Equal("kept@flowos.local", (await UserAsync(userId)).Email);
    }

    public void Dispose() => _factory.Dispose();

    private async Task<Guid> SeedTelegramAccountAsync(string? confirmedEmail = null)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreateTelegramKeyedUser(Interlocked.Increment(ref _telegramIdCounter));
        if (confirmedEmail is not null)
        {
            user.Email = confirmedEmail;
            user.EmailConfirmed = true;
        }

        var created = await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        Assert.Equal(AccountKeyKind.Telegram, user.KeyKind);
        Assert.False(await userManager.HasPasswordAsync(user));

        return user.Id;
    }

    private async Task<FlowOSUser> UserAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        return (await userManager.FindByIdAsync(userId.ToString()))!;
    }

    private static string? ExtractCookie(HttpResponseMessage response, string name)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var cookies))
            return null;

        return cookies.FirstOrDefault(c => c.StartsWith(name + "=", StringComparison.Ordinal))?.Split(';', 2)[0];
    }

    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", _sourceIp);
        return client;
    }

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client, Guid userId, string path, (string Key, string Value)[] form, string? cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent(form.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());
        if (cookie is not null)
            request.Headers.Add("Cookie", cookie);

        return await client.SendAsync(request);
    }

    private sealed record Letter(string Email, string Code);

    private sealed class CapturingEmailAddCodeMailer : IEmailAddCodeMailer
    {
        public List<Letter> Sent { get; } = [];

        public bool Delivers { get; set; } = true;

        public Task<bool> SendAsync(string email, string code, CancellationToken cancellationToken)
        {
            if (Delivers)
                Sent.Add(new Letter(email, code));

            return Task.FromResult(Delivers);
        }
    }

    private sealed class SteppingClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
