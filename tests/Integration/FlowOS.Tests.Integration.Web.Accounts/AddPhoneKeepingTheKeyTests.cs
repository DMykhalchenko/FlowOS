// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// DEC-432 item 4 (#12166, layer 5) — with <c>Release.Account.KeyWithoutPhone</c> on, an account keyed by its e-mail or Telegram id ADDS a
/// phone in «Безпека»: the code confirms it and it is stored, while the key stays what the account was born as. A number that is another
/// account's key, or confirmed on another account, is refused and nothing moves. The flag-off twin keeps today's key move (#5408).
/// </summary>
public sealed class AddPhoneKeepingTheKeyTests : IClassFixture<AddPhoneKeepingTheKeyTests.Factory>
{
    private const string Back = "/me/settings?active=security";

    private readonly Factory _fixture;
    private readonly string _sourceIp = $"198.51.102.{Interlocked.Increment(ref _sourceIpCounter) % 250 + 1}";

    private static int _sourceIpCounter;

    private static long _telegramIds = 7_120_100_000;

    public AddPhoneKeepingTheKeyTests(Factory fixture)
    {
        _fixture = fixture;
        _fixture.Inner.Sms.Sent.Clear();
    }

    public sealed class Factory : IDisposable
    {
        public Factory() =>
            FlagOn = Inner.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?> { ["Release:Account:KeyWithoutPhone"] = "true" })));

        public AccountKeyPhoneChangeWebFactory Inner { get; } = new();

        public WebApplicationFactory<Program> FlagOn { get; }

        public void Dispose()
        {
            FlagOn.Dispose();
            Inner.Dispose();
        }
    }

    [Theory]
    [InlineData("email", "+380671120101")]
    [InlineData("telegram", "+380671120102")]
    public async Task AnAccountWithAnotherKey_AddsAConfirmedPhone_AndKeepsItsKey(string keyKind, string phone)
    {
        var (userId, keyBefore) = await SeedAsync(_fixture.FlagOn, keyKind);
        using var client = NewClient(_fixture.FlagOn);

        var confirm = await AddPhoneAsync(client, userId, phone);

        Assert.Contains("ok=phone_number_changed", confirm.Headers.Location!.OriginalString, StringComparison.Ordinal);
        var user = await FindAsync(_fixture.FlagOn, userId);
        Assert.Equal(keyBefore, user.UserName);
        Assert.Equal(phone, user.PhoneNumber);
        Assert.True(user.PhoneNumberConfirmed);
    }

    [Fact]
    public async Task ANumberThatIsAnotherAccountsKey_IsRefusedBeforeAnyCode_AndNothingMoves()
    {
        var taken = SeedPhones.For("l5-taken");
        using (var scope = _fixture.FlagOn.Services.CreateScope())
        {
            var other = FlowOSUser.CreatePlatformUser(taken);
            Assert.True((await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().CreateAsync(other)).Succeeded);
        }

        var (userId, _) = await SeedAsync(_fixture.FlagOn, "email");
        using var client = NewClient(_fixture.FlagOn);
        var send = await PostAsync(client, userId, "/account/change-phone-number", [("NewPhoneNumber", taken.Value)], cookie: null);

        Assert.Contains("error=phone_number_taken", send.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.DoesNotContain(_fixture.Inner.Sms.Sent, m => m.To == taken.Value);
        Assert.Null((await FindAsync(_fixture.FlagOn, userId)).PhoneNumber);
    }

    [Fact]
    public async Task ANumberConfirmedOnAnotherAccount_IsRefused_AndNothingMoves()
    {
        const string phone = "+380671120103";
        var (otherId, _) = await SeedAsync(_fixture.FlagOn, "telegram");
        using (var scope = _fixture.FlagOn.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var other = (await users.FindByIdAsync(otherId.ToString()))!;
            other.PhoneNumber = phone;
            other.PhoneNumberConfirmed = true;
            Assert.True((await users.UpdateAsync(other)).Succeeded);
        }

        var (userId, _) = await SeedAsync(_fixture.FlagOn, "email");
        using var client = NewClient(_fixture.FlagOn);
        var send = await PostAsync(client, userId, "/account/change-phone-number", [("NewPhoneNumber", phone)], cookie: null);

        Assert.Contains("error=phone_confirmed_by_another_account", send.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Null((await FindAsync(_fixture.FlagOn, userId)).PhoneNumber);
    }

    // The control: the flag off, the same e-mail-keyed account and walk — the key moves to the number, as #5408 does today.
    [Fact]
    public async Task WithTheFlagOff_TheSameWalk_MovesTheKey()
    {
        const string phone = "+380671120104";
        var (userId, _) = await SeedAsync(_fixture.Inner, "email");
        using var client = NewClient(_fixture.Inner);

        await AddPhoneAsync(client, userId, phone);

        Assert.Equal(phone, (await FindAsync(_fixture.Inner, userId)).UserName);
    }

    private async Task<HttpResponseMessage> AddPhoneAsync(HttpClient client, Guid userId, string phone)
    {
        var send = await PostAsync(client, userId, "/account/change-phone-number", [("NewPhoneNumber", phone)], cookie: null);
        Assert.Contains("phase=code", send.Headers.Location!.OriginalString, StringComparison.Ordinal);
        var pending = send.Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith("flowos_pending_phone_change=", StringComparison.Ordinal)).Split(';', 2)[0];

        var message = Assert.Single(_fixture.Inner.Sms.Sent, m => m.To == phone);
        var code = Regex.Match(message.Text, @"\d{4,8}").Value;
        var confirm = await PostAsync(client, userId, "/account/change-phone-number/confirm", [("Code", code)], pending);
        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.StartsWith(Back, confirm.Headers.Location!.OriginalString, StringComparison.Ordinal);
        return confirm;
    }

    private static async Task<(Guid UserId, string Key)> SeedAsync(WebApplicationFactory<Program> factory, string keyKind)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = keyKind == "email"
            ? FlowOSUser.CreateEmailKeyedUser($"l5-{Guid.NewGuid():N}@flowos.local")
            : FlowOSUser.CreateTelegramKeyedUser(Interlocked.Increment(ref _telegramIds));
        Assert.True((await users.CreateAsync(user)).Succeeded);
        return (user.Id, user.UserName!);
    }

    private static async Task<FlowOSUser> FindAsync(WebApplicationFactory<Program> factory, Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(userId.ToString()))!;
    }

    private HttpClient NewClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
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
