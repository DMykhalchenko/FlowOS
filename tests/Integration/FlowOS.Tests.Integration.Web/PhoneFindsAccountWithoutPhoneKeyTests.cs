// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// DEC-432 item 4 (#12166, layer 5) — with <c>Release.Account.KeyWithoutPhone</c> on, the phone door finds an account keyed by its e-mail or
/// Telegram id by the number that account CONFIRMED, so a later phone sign-in is that account's, never a second one. A merely claimed number
/// and a number confirmed on two accounts keep their refusals, and the flag-off twin keeps today's letter-or-refusal.
/// </summary>
public sealed class PhoneFindsAccountWithoutPhoneKeyTests : IClassFixture<PhoneFindsAccountWithoutPhoneKeyTests.Factory>
{
    private readonly Factory _fixture;

    public PhoneFindsAccountWithoutPhoneKeyTests(Factory fixture)
    {
        _fixture = fixture;
        _fixture.Inner.Sms.Sent.Clear();
    }

    public sealed class Factory : IDisposable
    {
        public Factory() =>
            FlagOn = Inner.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?> { ["Release:Account:KeyWithoutPhone"] = "true" })));

        public PhoneRecoveryWebFactory Inner { get; } = new();

        public WebApplicationFactory<Program> FlagOn { get; }

        public void Dispose()
        {
            FlagOn.Dispose();
            Inner.Dispose();
        }
    }

    [Theory]
    [InlineData("email", "+380681120001")]
    [InlineData("telegram", "+380681120002")]
    public async Task ANumberConfirmedOnAnAccountWithAnotherKey_SignsIntoThatAccount_AndMakesNoSecond(string keyKind, string phone)
    {
        var key = AccountPhoneKey.Create(phone);
        var holder = await SeedHolderAsync(_fixture.FlagOn, keyKind, key, confirmed: true);

        using var client = NewClient(_fixture.FlagOn);
        await Start(client, key.Value);
        var confirm = await Confirm(client, SoleCodeSentTo(key));

        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        var location = confirm.Headers.Location!.OriginalString;
        Assert.DoesNotContain("error=", location, StringComparison.Ordinal);
        Assert.DoesNotContain("gate=new-account", location, StringComparison.Ordinal);
        Assert.Contains(confirm.Headers.GetValues("Set-Cookie"),
            c => c.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));

        using var scope = _fixture.FlagOn.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.Null(await users.FindByNameAsync(key.Value));
        Assert.Equal(holder, Assert.Single(users.Users.Where(u => u.PhoneNumber == key.Value)).Id);
    }

    // A claim is not proof: the account that merely typed the number is not signed into on the strength of this code.
    [Fact]
    public async Task ANumberMerelyClaimedOnAnAccountWithAnotherKey_SignsNobodyIn()
    {
        var key = AccountPhoneKey.Create("+380681120003");
        await SeedHolderAsync(_fixture.FlagOn, "email", key, confirmed: false);

        using var client = NewClient(_fixture.FlagOn);
        await Start(client, key.Value);
        var confirm = await Confirm(client, SoleCodeSentTo(key));

        Assert.DoesNotContain(
            confirm.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            c => c.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
        using var scope = _fixture.FlagOn.Services.CreateScope();
        Assert.Null(await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByNameAsync(key.Value));
    }

    [Fact]
    public async Task ANumberConfirmedOnTwoAccounts_IsRefusedAsASplit()
    {
        var key = AccountPhoneKey.Create("+380681120004");
        await SeedHolderAsync(_fixture.FlagOn, "email", key, confirmed: true);
        await SeedHolderAsync(_fixture.FlagOn, "telegram", key, confirmed: true);

        using var client = NewClient(_fixture.FlagOn);
        await Start(client, key.Value);
        var confirm = await Confirm(client, SoleCodeSentTo(key));

        Assert.Contains("error=phone_split_across_accounts", confirm.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.DoesNotContain(
            confirm.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            c => c.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    // The control: the flag off, the identical account and walk — no sign-in, as today (a claim letter, or the refusal when none can go).
    [Fact]
    public async Task WithTheFlagOff_TheSameConfirmedNumber_SignsNobodyIn()
    {
        var key = AccountPhoneKey.Create("+380681120005");
        await SeedHolderAsync(_fixture.Inner, "email", key, confirmed: true);

        using var client = NewClient(_fixture.Inner);
        await Start(client, key.Value);
        var confirm = await Confirm(client, SoleCodeSentTo(key));

        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.DoesNotContain(
            confirm.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            c => c.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    private static async Task<Guid> SeedHolderAsync(WebApplicationFactory<Program> factory, string keyKind, AccountPhoneKey phone, bool confirmed)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = keyKind == "email"
            ? FlowOSUser.CreateEmailKeyedUser($"holder-{Guid.NewGuid():N}@flowos.local")
            : FlowOSUser.CreateTelegramKeyedUser(Interlocked.Increment(ref _telegramIds));
        Assert.True((await users.CreateAsync(user)).Succeeded);
        user.PhoneNumber = phone.Value;
        user.PhoneNumberConfirmed = confirmed;
        Assert.True((await users.UpdateAsync(user)).Succeeded);
        return user.Id;
    }

    private string SoleCodeSentTo(AccountPhoneKey key)
    {
        var message = Assert.Single(_fixture.Inner.Sms.Sent, m => m.To == key.Value);
        var match = Regex.Match(message.Text, @"\d{4,8}");
        Assert.True(match.Success, $"No code in the message: {message.Text}");
        return match.Value;
    }

    private static int _callerSeed;

    private static long _telegramIds = 7_120_200_000;

    private static HttpClient NewClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"198.51.101.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }

    private static Task<HttpResponseMessage> Start(HttpClient client, string phone) =>
        client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent([new KeyValuePair<string, string>("PhoneNumber", phone)]));

    private static Task<HttpResponseMessage> Confirm(HttpClient client, string code) =>
        client.PostAsync("/account/sign-in/phone/confirm", new FormUrlEncodedContent([new KeyValuePair<string, string>("Code", code)]));
}
