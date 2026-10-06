// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #6673 — the door's `?intent=` through the phone channel, from the real GET that remembers it to the name
/// gate that spends it. Intent chooses a new account's first screen and nothing else: the host case is the one
/// that matters most, because /onboarding/host is where a tenant gets made — and landing there must not be it.
/// </summary>
public sealed class RegistrationIntentPhoneDoorTests(RegisterFacetWebFactory factory) : IClassFixture<RegisterFacetWebFactory>
{
    private const string Phone = "+380501234567";

    private readonly RegisterFacetWebFactory _factory = Fresh(factory);

    private static RegisterFacetWebFactory Fresh(RegisterFacetWebFactory factory)
    {
        factory.Sms.Sent.Clear();
        return factory.ResetPlatformStore();
    }

    private HttpClient NewClient() => _factory.CreateClient(
        new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private async Task<HttpResponseMessage> OpenTheDoorAsync(HttpClient client, string intent)
    {
        var door = await client.GetAsync($"/account/sign-in?mode=register&intent={intent}");
        Assert.Equal(HttpStatusCode.OK, door.StatusCode);
        return door;
    }

    private async Task<HttpResponseMessage> WalkTheDoorAsync(HttpClient client)
    {
        var stepOne = await client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("PhoneNumber", Phone)]));
        Assert.Contains("phase=code", stepOne.Headers.Location?.OriginalString);

        var message = Assert.Single(_factory.Sms.Sent);
        var code = System.Text.RegularExpressions.Regex.Match(message.Text, @"\d{4,8}").Value;
        _factory.Sms.Sent.Clear();

        return await client.PostAsync("/account/sign-in/phone/confirm", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("Code", code)]));
    }

    private static Task<HttpResponseMessage> PassTheNameGateAsync(HttpClient client) =>
        client.PostAsync("/account/complete-profile", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("DisplayName", "New Comer")]));

    [Fact]
    public async Task TheDoor_RemembersAValidIntent_InItsCookie()
    {
        using var client = NewClient();

        var door = await OpenTheDoorAsync(client, "host");

        Assert.Contains(
            door.Headers.GetValues("Set-Cookie"),
            c => c.StartsWith($"{RegistrationIntentCookie.Name}=host", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheDoor_RemembersNothing_ForAnUnknownIntent()
    {
        using var client = NewClient();

        var door = await OpenTheDoorAsync(client, "admin");

        Assert.DoesNotContain(
            door.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            c => c.StartsWith(RegistrationIntentCookie.Name, StringComparison.Ordinal));
    }

    [Fact]
    public async Task HostIntent_LandsOnHostOnboarding_AndCreatesNoTenant_AndGrantsNoRole()
    {
        using var client = NewClient();
        await OpenTheDoorAsync(client, "host");

        var registered = await WalkTheDoorAsync(client);
        // The name gate still comes first (DEC-121); the intent rides the conversion event beside it.
        Assert.Equal(
            "/settings?active=profile&gate=new-account&fos_evt=signup_complete&fos_ep_intent=host",
            registered.Headers.Location?.OriginalString);

        var gate = await PassTheNameGateAsync(client);
        Assert.Equal("/onboarding/host", gate.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByNameAsync(Phone);
        Assert.NotNull(user);
        Assert.Null(user!.TenantId);
        Assert.False(await userManager.IsInRoleAsync(user, FlowOSRoles.Host));
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Tenants.CountAsync());
    }

    [Fact]
    public async Task TeachIntent_LandsOnTheTeacherFacetCard_AndGrantsNoTeacherRole()
    {
        using var client = NewClient();
        await OpenTheDoorAsync(client, "teach");
        await WalkTheDoorAsync(client);

        var gate = await PassTheNameGateAsync(client);

        Assert.Equal("/activate", gate.Headers.Location?.OriginalString);
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByNameAsync(Phone);
        Assert.False(await userManager.IsInRoleAsync(user!, FlowOSRoles.Teacher));
    }

    [Fact]
    public async Task LearnIntent_KeepsTodaysPath_ThroughDisciplines()
    {
        using var client = NewClient();
        await OpenTheDoorAsync(client, "learn");
        await WalkTheDoorAsync(client);

        var gate = await PassTheNameGateAsync(client);

        Assert.Equal("/me/settings/disciplines", gate.Headers.Location?.OriginalString);
    }

    // Spent at the gate: an intent routes one new account, and must not steer the next one made in this browser.
    [Fact]
    public async Task TheNameGate_SpendsTheIntent()
    {
        using var client = NewClient();
        await OpenTheDoorAsync(client, "host");
        await WalkTheDoorAsync(client);

        var gate = await PassTheNameGateAsync(client);
        var again = await PassTheNameGateAsync(client);

        Assert.Contains(
            gate.Headers.GetValues("Set-Cookie"),
            c => c.StartsWith($"{RegistrationIntentCookie.Name}=;", StringComparison.Ordinal));
        Assert.Equal("/me/settings/disciplines", again.Headers.Location?.OriginalString);
    }

    // A returning sign-in is not a registration: the intent routes nothing, and the door goes where it always did.
    // It is also SPENT there, so the next registration made in this browser — on a shared device, somebody
    // else's — does not inherit it.
    [Fact]
    public async Task AReturningSignIn_IgnoresTheIntent_AndSpendsIt()
    {
        using (var first = NewClient())
            await WalkTheDoorAsync(first);

        using var client = NewClient();
        await OpenTheDoorAsync(client, "host");
        var signedIn = await WalkTheDoorAsync(client);

        Assert.Equal("/me/feed", signedIn.Headers.Location?.OriginalString);
        Assert.Contains(
            signedIn.Headers.GetValues("Set-Cookie"),
            c => c.StartsWith($"{RegistrationIntentCookie.Name}=;", StringComparison.Ordinal));
    }

    // The invitation is the more specific errand (the door hides the intent line for it), so it wins here too:
    // an invited client passes the name gate into disciplines, not onto the teacher facet card.
    [Fact]
    public async Task AnInvitedRegistration_IsNotRoutedByTheIntent()
    {
        using var client = NewClient();
        await OpenTheDoorAsync(client, "teach");

        var stepOne = await client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("PhoneNumber", Phone),
            new KeyValuePair<string, string>("Invite", "no-such-invite-6673"),
        ]));
        Assert.Contains("phase=code", stepOne.Headers.Location?.OriginalString);
        var code = System.Text.RegularExpressions.Regex.Match(Assert.Single(_factory.Sms.Sent).Text, @"\d{4,8}").Value;
        _factory.Sms.Sent.Clear();
        var registered = await client.PostAsync("/account/sign-in/phone/confirm", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("Code", code)]));
        Assert.DoesNotContain("fos_ep_intent", registered.Headers.Location?.OriginalString);

        var gate = await PassTheNameGateAsync(client);

        Assert.Equal("/me/settings/disciplines", gate.Headers.Location?.OriginalString);
    }

    // The gate adds a recovery email, which refreshes the sign-in; that refresh must not spend the intent the
    // gate is about to route by.
    [Fact]
    public async Task TheNameGate_WithAnEmail_StillRoutesByTheIntent()
    {
        using var client = NewClient();
        await OpenTheDoorAsync(client, "host");
        await WalkTheDoorAsync(client);

        var gate = await client.PostAsync("/account/complete-profile", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("DisplayName", "New Comer"),
            new KeyValuePair<string, string>("Email", "intent-6673@flowos.local"),
        ]));

        Assert.Equal("/onboarding/host", gate.Headers.Location?.OriginalString);
    }
}
