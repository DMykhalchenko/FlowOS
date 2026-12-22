// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// net11 3.6 (#11871) — the shell's sign-in logic against the real host: the system browser is played by a request to /connect/authorize as the signed-in person (the web's own
// sign-in is the test header here), the redirect it answers is the link the app receives, and everything after is FirstPartySignIn and the real handler pipeline.
[Trait("Category", "RequiresContainer")]
public sealed class FirstPartySignInEndToEndTests
{
    [Fact]
    public async Task SignIn_MakesTheCallerThePersonWhoSignedInTheBrowser_AndSignOutEndsTheSession()
    {
        await using var host = await FirstPartyHost.StartAsync();
        var userId = await CreateUserAsync(host);
        var options = new FirstPartyHttpOptions { BaseAddress = host.Server.BaseAddress };
        var tokens = new MemoryTokens();
        var pending = new MemoryPendingSignInStore();
        var browser = new PlayedBrowser(host, userId);
        var signIn = new FirstPartySignIn(new HttpClient(host.Server.CreateHandler()), tokens, pending, browser, Microsoft.Extensions.Options.Options.Create(options), TimeProvider.System);

        await signIn.BeginAsync(CancellationToken.None);
        Assert.True(signIn.IsCallback(browser.Callback!));
        await signIn.CompleteAsync(browser.Callback!, new FirstPartyDevice(Guid.NewGuid().ToString("N"), "Pixel of the test"), CancellationToken.None);

        var api = FirstPartyHttpPipeline.Create(tokens, options, TimeProvider.System, host.Server.CreateHandler());
        using (var me = await api.GetAsync("/api/me"))
        {
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
            Assert.Contains(userId.ToString(), await me.Content.ReadAsStringAsync());
        }

        var access = (await tokens.ReadAsync(CancellationToken.None))!.AccessToken;
        Assert.True(await signIn.SignOutAsync(CancellationToken.None));

        Assert.Null(await tokens.ReadAsync(CancellationToken.None));
        var raw = new HttpClient(host.Server.CreateHandler()) { BaseAddress = host.Server.BaseAddress };
        raw.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", access);
        Assert.Equal(HttpStatusCode.Unauthorized, (await raw.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task ACallbackWithAnotherState_ExchangesNothing()
    {
        await using var host = await FirstPartyHost.StartAsync();
        var userId = await CreateUserAsync(host);
        var tokens = new MemoryTokens();
        var browser = new PlayedBrowser(host, userId);
        var signIn = new FirstPartySignIn(
            new HttpClient(host.Server.CreateHandler()), tokens, new MemoryPendingSignInStore(), browser,
            Microsoft.Extensions.Options.Options.Create(new FirstPartyHttpOptions { BaseAddress = host.Server.BaseAddress }), TimeProvider.System);
        await signIn.BeginAsync(CancellationToken.None);
        var forged = new Uri(browser.Callback!.GetLeftPart(UriPartial.Path) + "?code=" + System.Web.HttpUtility.ParseQueryString(browser.Callback.Query)["code"] + "&state=forged");

        await Assert.ThrowsAsync<FirstPartySignInException>(() => signIn.CompleteAsync(forged, new FirstPartyDevice("d", "d"), CancellationToken.None));

        Assert.Null(await tokens.ReadAsync(CancellationToken.None));
    }

    private static async Task<Guid> CreateUserAsync(FirstPartyHost host)
    {
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var email = $"shell-{Guid.NewGuid():N}@flowos.local";
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        Assert.True((await users.CreateAsync(user)).Succeeded);
        return user.Id;
    }

    private sealed class PlayedBrowser(FirstPartyHost host, Guid userId) : ISignInBrowser
    {
        public Uri? Callback { get; private set; }

        public async Task OpenAsync(Uri address, CancellationToken cancellationToken)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, address.PathAndQuery);
            request.Headers.Add(FirstPartyTestAuth.Header, userId.ToString());
            using var response = await new HttpClient(host.Server.CreateHandler()) { BaseAddress = host.Server.BaseAddress }.SendAsync(request, cancellationToken);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Callback = response.Headers.Location;
        }
    }

    private sealed class MemoryTokens : IFirstPartyTokenStore
    {
        private FirstPartyTokens? _tokens;

        public Task<FirstPartyTokens?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(_tokens);

        public Task WriteAsync(FirstPartyTokens tokens, CancellationToken cancellationToken)
        {
            _tokens = tokens;
            return Task.CompletedTask;
        }

        public Task ClearAsync(CancellationToken cancellationToken)
        {
            _tokens = null;
            return Task.CompletedTask;
        }
    }
}
