// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #11551 — a recipient with no account opens a gift, signs in with a phone number and creates one. The door replaces the return address with the name gate; the gate must lead back to the gift.
/// </summary>
public sealed class GiftReturnPhoneDoorTests(RegisterFacetWebFactory factory) : IClassFixture<RegisterFacetWebFactory>
{
    private const string Phone = "+380501234567";
    private const string GiftLink = "/gift/Ab3_efgh-j0123456789AB";

    private readonly RegisterFacetWebFactory _factory = Fresh(factory);

    private static RegisterFacetWebFactory Fresh(RegisterFacetWebFactory factory)
    {
        factory.Sms.Sent.Clear();
        return factory.ResetPlatformStore();
    }

    private HttpClient NewClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private async Task<HttpResponseMessage> WalkTheDoorAsync(HttpClient client, string returnUrl)
    {
        var stepOne = await client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("PhoneNumber", Phone),
            new KeyValuePair<string, string>("ReturnUrl", returnUrl),
        ]));
        Assert.Contains("phase=code", stepOne.Headers.Location?.OriginalString);

        var message = Assert.Single(_factory.Sms.Sent);
        var code = System.Text.RegularExpressions.Regex.Match(message.Text, @"\d{4,8}").Value;
        _factory.Sms.Sent.Clear();

        return await client.PostAsync("/account/sign-in/phone/confirm", new FormUrlEncodedContent([new KeyValuePair<string, string>("Code", code)]));
    }

    private static Task<HttpResponseMessage> PassTheNameGateAsync(HttpClient client, string name = "New Comer") =>
        client.PostAsync("/account/complete-profile", new FormUrlEncodedContent([new KeyValuePair<string, string>("DisplayName", name)]));

    [Fact]
    public async Task ANewAccount_PassesTheNameGate_BackToTheGift()
    {
        using var client = NewClient();

        var registered = await WalkTheDoorAsync(client, GiftLink);
        Assert.StartsWith("/settings?active=profile&gate=new-account", registered.Headers.Location?.OriginalString);

        // A refused first try keeps the errand.
        var refused = await PassTheNameGateAsync(client, name: " ");
        Assert.Contains("error=display_name_required", refused.Headers.Location?.OriginalString);

        var gate = await PassTheNameGateAsync(client);

        Assert.Equal(GiftLink, gate.Headers.Location?.OriginalString);
        // Spent: it routes one new account once.
        var again = await PassTheNameGateAsync(client);
        Assert.Equal("/me/settings/disciplines", again.Headers.Location?.OriginalString);
    }

    // #13571 — D32-A6: continuing past the name step records the published versions, once.
    [Fact]
    public async Task PassingTheNameGate_RecordsTheDocumentsAccepted()
    {
        using var client = NewClient();
        await WalkTheDoorAsync(client, "/me/payments");
        Assert.Null((await TheAccountAsync()).DocumentsAcceptedAtUtc);

        await PassTheNameGateAsync(client);
        var first = await TheAccountAsync();
        Assert.Equal((3, 2), (first.AcceptedTermsVersion, first.AcceptedPolicyVersion));
        Assert.NotNull(first.DocumentsAcceptedAtUtc);

        await PassTheNameGateAsync(client, "Another Name");
        Assert.Equal(first.DocumentsAcceptedAtUtc, (await TheAccountAsync()).DocumentsAcceptedAtUtc);
    }

    private async Task<FlowOSUser> TheAccountAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        return Assert.Single(await users.Users.AsNoTracking().Where(u => u.UserName!.Contains(Phone.TrimStart('+'))).ToListAsync());
    }

    [Fact]
    public async Task AnyOtherReturnAddress_GoesOnFromTheGateAsBefore()
    {
        using var client = NewClient();
        var registered = await WalkTheDoorAsync(client, "/me/payments");
        Assert.DoesNotContain(
            registered.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            c => c.StartsWith(RegistrationReturnCookie.Name, StringComparison.Ordinal));

        var gate = await PassTheNameGateAsync(client);

        Assert.Equal("/me/settings/disciplines", gate.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task AReturningSignIn_GoesStraightToTheGift()
    {
        using (var first = NewClient())
            await WalkTheDoorAsync(first, "/me/feed");

        using var client = NewClient();
        var signedIn = await WalkTheDoorAsync(client, GiftLink);

        Assert.Equal(GiftLink, signedIn.Headers.Location?.OriginalString);
    }
}
