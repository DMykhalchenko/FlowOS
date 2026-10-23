// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #8379/DEC-378 — an account with no password changes its e-mail by a code in SMS to its OWN confirmed number. The control for every
/// refusal below is the success test: the same account, number and address change go through once the code is right, so each refusal
/// is the missing proof and nothing else. Run against the in-process host with the capturing SMS sender; no real SMS leaves.
/// </summary>
public sealed class AccountEmailChangeByCodeEndpointTests(AccountKeyPhoneChangeWebFactory factory)
    : IClassFixture<AccountKeyPhoneChangeWebFactory>
{
    private const string NewEmail = "social-new@flowos.local";
    private const string PendingCookie = "flowos_pending_email_change";

    private readonly AccountKeyPhoneChangeWebFactory _factory = Fresh(factory);

    private readonly string _sourceIp = $"203.0.113.{Interlocked.Increment(ref _sourceIpCounter) % 250 + 1}";

    private static int _sourceIpCounter;

    private static AccountKeyPhoneChangeWebFactory Fresh(AccountKeyPhoneChangeWebFactory factory)
    {
        factory.Sms.Sent.Clear();
        factory.TelegramBindings.Bindings.Clear();
        return factory.ResetPlatformStore();
    }

    [Fact]
    public async Task SendThenConfirm_ChangesTheAddress_OfAnAccountWithNoPassword()
    {
        var (userId, key) = await SeedPasswordlessAsync("by-code");
        using var client = NewClient();

        var send = await PostAsync(client, userId, "/account/change-email", [("Email", NewEmail)], cookie: null);

        Assert.Contains("phase=email-code", send.Headers.Location!.OriginalString);
        Assert.Equal("social@flowos.local", await EmailOfAsync(userId));   // not yet: the code has not been redeemed
        var cookie = ExtractCookie(send, PendingCookie);
        Assert.NotNull(cookie);
        var code = SoleCodeSentTo(key);

        var confirm = await PostAsync(client, userId, "/account/change-email/confirm", [("Code", code)], cookie);

        Assert.Contains("ok=email", confirm.Headers.Location!.OriginalString);
        Assert.Equal(NewEmail, await EmailOfAsync(userId));
    }

    [Fact]
    public async Task Confirm_WithAWrongCode_LeavesTheAddressUnchanged()
    {
        var (userId, key) = await SeedPasswordlessAsync("wrong-code");
        using var client = NewClient();
        var send = await PostAsync(client, userId, "/account/change-email", [("Email", NewEmail)], cookie: null);
        var cookie = ExtractCookie(send, PendingCookie);
        var real = SoleCodeSentTo(key);

        var confirm = await PostAsync(client, userId, "/account/change-email/confirm",
            [("Code", real == "000000" ? "111111" : "000000")], cookie);

        Assert.Contains("error=otp_incorrect", confirm.Headers.Location!.OriginalString);
        Assert.Equal("social@flowos.local", await EmailOfAsync(userId));
    }

    [Fact]
    public async Task Confirm_WithNoPendingCookie_IsRefused_AndChangesNothing()
    {
        var (userId, _) = await SeedPasswordlessAsync("no-cookie");
        using var client = NewClient();

        var confirm = await PostAsync(client, userId, "/account/change-email/confirm", [("Code", "123456")], cookie: null);

        Assert.Contains("error=email_change_session_expired", confirm.Headers.Location!.OriginalString);
        Assert.Equal("social@flowos.local", await EmailOfAsync(userId));
    }

    [Fact]
    public async Task Send_WhenTheNumberIsNotConfirmed_IsRefused_AndSendsNoCode()
    {
        var (userId, _) = await SeedPasswordlessAsync("unconfirmed", phoneConfirmed: false);
        using var client = NewClient();

        var send = await PostAsync(client, userId, "/account/change-email", [("Email", NewEmail)], cookie: null);

        Assert.Contains("error=email_password_required", send.Headers.Location!.OriginalString);
        Assert.Empty(_factory.Sms.Sent);
        Assert.Equal("social@flowos.local", await EmailOfAsync(userId));
    }

    [Fact]
    public async Task Send_WhenTheAddressBelongsToAnotherAccount_IsRefused_AndSendsNoCode()
    {
        await SeedPasswordlessAsync("holder", email: NewEmail);
        var (userId, _) = await SeedPasswordlessAsync("wants-it");
        using var client = NewClient();

        var send = await PostAsync(client, userId, "/account/change-email", [("Email", NewEmail)], cookie: null);

        Assert.Contains("error=email_taken", send.Headers.Location!.OriginalString);
        Assert.Empty(_factory.Sms.Sent);
    }

    // #5413's hazard, for this purpose: a stranger minting a newer sign-in code for the same number must not displace this one.
    [Fact]
    public async Task Confirm_SucceedsWithItsOwnCode_EvenAfterAStrangerMintsANewerPhoneOwnershipCodeForTheSameNumber()
    {
        var (userId, key) = await SeedPasswordlessAsync("racing");
        using var client = NewClient();
        var send = await PostAsync(client, userId, "/account/change-email", [("Email", NewEmail)], cookie: null);
        var cookie = ExtractCookie(send, PendingCookie);
        var code = SoleCodeSentTo(key);

        var stranger = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/account/phone-otp/send")
        {
            Content = new StringContent($$"""{"PhoneNumber":"{{key.Value}}"}""", System.Text.Encoding.UTF8, "application/json"),
        });
        Assert.Equal(HttpStatusCode.OK, stranger.StatusCode);
        Assert.Equal(2, _factory.Sms.Sent.Count(m => m.To == key.Value));

        var confirm = await PostAsync(client, userId, "/account/change-email/confirm", [("Code", code)], cookie);

        Assert.Contains("ok=email", confirm.Headers.Location!.OriginalString);
    }

    // A code that could not be sent leaves the person on the address step: no code step, no pending cookie, nothing changed. Control:
    // the same account and request succeed above with a sender that delivers.
    [Fact]
    public async Task Send_WhenTheSmsCannotBeDelivered_StaysOnTheAddressStep_AndSetsNoPendingCookie()
    {
        using var failing = _factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISmsSender>();
            services.AddSingleton<ISmsSender>(new UndeliverableSmsSender());
        }));
        var (userId, _) = await SeedPasswordlessAsync("undeliverable", factory: failing);
        using var client = failing.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", _sourceIp);

        var send = await PostAsync(client, userId, "/account/change-email", [("Email", NewEmail)], cookie: null);

        var location = send.Headers.Location!.OriginalString;
        Assert.Contains("error=email_code_send_failed", location);
        Assert.DoesNotContain("phase=email-code", location);
        Assert.Null(ExtractCookie(send, PendingCookie));
    }

    private sealed class UndeliverableSmsSender : ISmsSender
    {
        public bool IsConfigured => true;

        public Task<bool> SendAsync(SmsMessage message, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private async Task<(Guid UserId, AccountPhoneKey Key)> SeedPasswordlessAsync(
        string seed, bool phoneConfirmed = true, string email = "social@flowos.local", WebApplicationFactory<Program>? factory = null)
    {
        using var scope = (factory ?? _factory).Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var key = SeedPhones.For(seed);
        var user = FlowOSUser.CreatePlatformUser(key, email);
        user.PhoneNumberConfirmed = phoneConfirmed;
        user.EmailConfirmed = true;
        var created = await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        Assert.False(await userManager.HasPasswordAsync(user));

        return (user.Id, key);
    }

    private async Task<string?> EmailOfAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        return (await userManager.FindByIdAsync(userId.ToString()))!.Email;
    }

    private string SoleCodeSentTo(AccountPhoneKey key) => SoleCode(_factory.Sms.Sent.Where(m => m.To == key.Value).ToList(), key);

    private static string SoleCode(IReadOnlyList<SmsMessage> sent, AccountPhoneKey key)
    {
        var message = Assert.Single(sent);
        var match = Regex.Match(message.Text, @"\d{4,8}");
        Assert.True(match.Success, $"No code found in the message body to {key.Value}: {message.Text}");
        return match.Value;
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
}
