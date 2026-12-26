// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// DEC-432 (#12166, layer 3) — with <c>Release.Account.KeyWithoutPhone</c> on, a NEW Google or Facebook account is born
/// from the callback itself: keyed by the address the provider vouched for, with no phone step. The flag-off path (the
/// #4821 phone interstitial) stays pinned by <see cref="SocialSignupProvisioningTests"/>.
/// </summary>
public sealed class SocialBirthWithoutPhoneTests : IClassFixture<SocialBirthWithoutPhoneTests.Factory>
{
    private readonly WebApplicationFactory<Program> _factory;

    public SocialBirthWithoutPhoneTests(Factory fixture) => _factory = fixture.FlagOn.ResetPlatformStore();

    public sealed class Factory : IDisposable
    {
        private readonly SocialSignupWebFactory _inner = new();

        public Factory() =>
            FlagOn = _inner.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?> { ["Release:Account:KeyWithoutPhone"] = "true" })));

        public WebApplicationFactory<Program> FlagOn { get; }

        public void Dispose()
        {
            FlagOn.Dispose();
            _inner.Dispose();
        }
    }

    [Theory]
    [InlineData("Google", "/account/google-callback", "google-key-12166")]
    [InlineData("Facebook", "/account/facebook-callback", "facebook-key-12166")]
    public async Task ANewAccount_IsBornFromTheCallback_KeyedByItsAddress_WithNoPhone(string provider, string callbackPath, string providerKey)
    {
        var email = $"new-{provider.ToLowerInvariant()}@flowos.local";
        using var client = NewClient();

        var response = await client.SendAsync(Callback(callbackPath, provider, providerKey, email, "Ганна Коваль"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/feed?fos_evt=signup_complete", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByEmailAsync(email);
        Assert.NotNull(user);
        Assert.Equal(email, user!.UserName);
        Assert.Equal(AccountKeyKind.Email, user.KeyKind);
        Assert.Equal(FlowOS.Web.Account.SignInWaysReader.WayOf(provider), user.SignedUpWith);
        Assert.NotNull(user.SignedUpWith);
        Assert.True(user.EmailConfirmed);
        Assert.Null(user.PhoneNumber);
        Assert.False(user.PhoneNumberConfirmed);
        Assert.Equal((3, 2), (user.AcceptedTermsVersion, user.AcceptedPolicyVersion));
        Assert.Null(user.TenantId);
        Assert.True(await users.IsInRoleAsync(user, FlowOSRoles.Student));
        Assert.Equal(user.Id, (await users.FindByLoginAsync(provider, providerKey))?.Id);

        var profile = await scope.ServiceProvider.GetRequiredService<IStudentProfileRepository>()
            .FindByActorAsync(PlatformActorId.From(user.Id), CancellationToken.None);
        Assert.Equal("Ганна Коваль", profile?.DisplayName);
    }

    [Fact]
    public async Task AProviderThatSendsNoName_LandsOnTheNewAccountNameGate()
    {
        const string email = "nameless-google@flowos.local";
        using var client = NewClient();

        var response = await client.SendAsync(Callback("/account/google-callback", "Google", "google-key-nameless", email, name: null));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/settings?active=profile&gate=new-account", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByEmailAsync(email);
        Assert.NotNull(user);
        var profile = await scope.ServiceProvider.GetRequiredService<IStudentProfileRepository>()
            .FindByActorAsync(PlatformActorId.From(user!.Id), CancellationToken.None);
        Assert.NotNull(profile);
        Assert.DoesNotContain("@", profile!.DisplayName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAddressAnAccountAlreadyHas_SignsIntoThatAccount_AndCreatesNoSecond()
    {
        const string email = "existing@flowos.local";
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var existing = FlowOSUser.CreateEmailKeyedUser(email);
            Assert.True((await users.CreateAsync(existing)).Succeeded);
        }

        using var client = NewClient();
        var response = await client.SendAsync(Callback("/account/google-callback", "Google", "google-key-existing", email, "Ганна"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/feed", response.Headers.Location?.OriginalString);

        using var after = _factory.Services.CreateScope();
        var all = after.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().Users
            .Where(u => u.Email == email).ToList();
        Assert.Single(all);
    }

    // DEC-432 item 9 — Facebook that sends no address builds no new flow: the door says so and offers its other ways, and no account is made.
    // The flag-off twin (the old completion page) stays pinned by the existing Facebook sign-up tests.
    [Fact]
    public async Task FacebookWithNoAddress_IsSentBackToTheDoorWithItsNote_AndCreatesNoAccount()
    {
        using var client = NewClient();
        var before = CountAccounts();

        var response = await client.SendAsync(Callback("/account/facebook-callback", "Facebook", "facebook-key-no-email", email: null, "Ганна"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.StartsWith("/account/sign-in", location, StringComparison.Ordinal);
        Assert.Contains("facebook_no_email", location, StringComparison.Ordinal);
        Assert.DoesNotContain("complete-facebook-signup", location, StringComparison.Ordinal);
        Assert.Equal(before, CountAccounts());
    }

    private int CountAccounts()
    {
        using var scope = _factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().Users.Count();
    }

    private HttpClient NewClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static HttpRequestMessage Callback(string path, string provider, string providerKey, string? email, string? name)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path + "?returnUrl=%2Ffeed");
        request.Headers.Add(FakeExternalAuthHandler.ProviderHeader, provider);
        request.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, providerKey);
        if (email is not null)
            request.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        if (name is not null)
            request.Headers.Add(FakeExternalAuthHandler.NameHeader, name);
        return request;
    }
}
