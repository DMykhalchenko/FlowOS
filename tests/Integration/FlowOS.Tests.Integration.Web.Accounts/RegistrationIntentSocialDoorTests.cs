// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #6673 — the door's `?intent=` survives a round trip through an external provider. The browser leaves for
/// Google/Meta and comes back through the callback and both complete-phone-signup steps; the intent cookie the
/// door wrote is what rides that trip, and the confirm step is where the new account is made and routed.
/// The challenge itself is not driven here — <see cref="FakeExternalAuthHandler"/> supplies the completed
/// external login — so the callback is called with the ReturnUrl the challenge produces for a door that
/// carried none: «Актуальне», after SanitizeReturnUrl's default.
/// </summary>
public sealed class RegistrationIntentSocialDoorTests(SocialSignupWebFactory factory) : IClassFixture<SocialSignupWebFactory>
{
    private const string Phone = "+380501234567";
    private const string DefaultReturnUrl = "/me/feed";

    private readonly SocialSignupWebFactory _factory = Fresh(factory);
    private readonly string _sourceIp = $"198.51.100.{Interlocked.Increment(ref _sourceIpCounter) % 250 + 1}";

    private static int _sourceIpCounter;

    private static SocialSignupWebFactory Fresh(SocialSignupWebFactory factory)
    {
        factory.FakeSender.Reset();
        return factory.ResetPlatformStore();
    }

    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", _sourceIp);
        return client;
    }

    private static HttpRequestMessage AsProvider(HttpRequestMessage request, string provider, string email)
    {
        request.Headers.Add(FakeExternalAuthHandler.ProviderHeader, provider);
        request.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, $"{provider}-key-6673");
        request.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        request.Headers.Add(FakeExternalAuthHandler.NameHeader, "New Comer");
        return request;
    }

    private async Task<string?> RegisterThroughAsync(HttpClient client, string intent, string provider, string email, string returnUrl)
    {
        var door = await client.GetAsync($"/account/sign-in?intent={intent}");
        Assert.Equal(HttpStatusCode.OK, door.StatusCode);

        var callback = await client.SendAsync(AsProvider(new HttpRequestMessage(HttpMethod.Get,
            $"/account/{provider.ToLowerInvariant()}-callback?returnUrl={Uri.EscapeDataString(returnUrl)}"), provider, email));
        Assert.StartsWith("/account/complete-phone-signup?", callback.Headers.Location?.OriginalString);

        var phone = await client.SendAsync(AsProvider(new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", Phone),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", returnUrl),
            ]),
        }, provider, email));
        Assert.StartsWith("/account/complete-phone-signup-form?phase=code", phone.Headers.Location?.OriginalString);

        var code = System.Text.RegularExpressions.Regex.Match(_factory.FakeSender.LastSentText!, @"\d{6}").Value;
        var confirm = await client.SendAsync(AsProvider(new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup/confirm")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", Phone),
                new KeyValuePair<string, string>("Code", code),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", returnUrl),
                new KeyValuePair<string, string>("FullName", "New Comer"),
            ]),
        }, provider, email));
        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        return confirm.Headers.Location?.OriginalString;
    }

    [Fact]
    public async Task TeachIntent_SurvivesGoogle_AndLandsOnTheTeacherFacetCard()
    {
        using var client = NewClient();

        var landing = await RegisterThroughAsync(client, "teach", "Google", "teach-6673@flowos.local", DefaultReturnUrl);

        Assert.Equal("/activate?fos_evt=signup_complete&fos_ep_intent=teach", landing);
    }

    [Fact]
    public async Task HostIntent_SurvivesFacebook_AndLandsOnHostOnboarding_WithNoTenant()
    {
        using var client = NewClient();

        var landing = await RegisterThroughAsync(client, "host", "Facebook", "host-6673@flowos.local", DefaultReturnUrl);

        Assert.Equal("/onboarding/host?fos_evt=signup_complete&fos_ep_intent=host", landing);
        using var scope = _factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByNameAsync(Phone);
        Assert.NotNull(user);
        Assert.Null(user!.TenantId);
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Tenants.CountAsync());
    }

    // A booking is a real errand (#5448); a hint does not outrank it.
    [Fact]
    public async Task AnExplicitReturnUrl_OutranksTheIntent()
    {
        const string booking = "/s/lotus/book/3f2b8c1e-0000-4000-8000-000000006673";
        using var client = NewClient();

        var landing = await RegisterThroughAsync(client, "host", "Google", "booking-6673@flowos.local", booking);

        // #11954 — /s loads no tag (DEC-331), so the signup marker is left off the booking address.
        Assert.Equal(booking, landing);
    }

    [Fact]
    public async Task LearnIntent_KeepsTheDefaultLanding()
    {
        using var client = NewClient();

        var landing = await RegisterThroughAsync(client, "learn", "Google", "learn-6673@flowos.local", DefaultReturnUrl);

        Assert.Equal($"{DefaultReturnUrl}?fos_evt=signup_complete&fos_ep_intent=learn", landing);
    }
}
