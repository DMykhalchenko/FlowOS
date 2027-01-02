// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.ClientHttp;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

public sealed class FirstPartySignInTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly FirstPartyDevice Device = new("0123456789abcdef", "Pixel of Olena");

    private sealed class RecordingBrowser : ISignInBrowser
    {
        public List<Uri> Opened { get; } = [];

        public Task OpenAsync(Uri address, CancellationToken cancellationToken)
        {
            Opened.Add(address);
            return Task.CompletedTask;
        }
    }

    private static (FirstPartySignIn SignIn, MemoryTokenStore Store, MemoryPendingSignInStore Pending, RecordingBrowser Browser, ScriptedServer Server) Build(
        params Func<HttpRequestMessage, HttpResponseMessage>[] answers)
    {
        var store = new MemoryTokenStore(null);
        var pending = new MemoryPendingSignInStore();
        var browser = new RecordingBrowser();
        var server = new ScriptedServer(answers);
        var signIn = new FirstPartySignIn(new HttpClient(server), store, pending, browser, Options.Default(), new TestClock(Now));
        return (signIn, store, pending, browser, server);
    }

    private static Uri CallbackFor(string state, string code = "fos_fc_x") => new($"https://flowos.in.ua/app-link/callback?code={code}&state={Uri.EscapeDataString(state)}");

    [Fact]
    public void Pkce_MatchesTheRfc7636Vector()
    {
        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", FirstPartyPkce.ChallengeOf("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
    }

    [Fact]
    public void Pkce_MakesA43CharacterVerifierAndChallengeFromUrlSafeCharacters()
    {
        var (verifier, challenge) = FirstPartyPkce.Create();

        Assert.Equal(43, verifier.Length);
        Assert.Equal(43, challenge.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", verifier + challenge);
        Assert.NotEqual(verifier, FirstPartyPkce.Create().Verifier);
    }

    [Fact]
    public async Task Begin_OpensTheSystemBrowserOnTheAuthorizeAddress_AndKeepsTheStateAndVerifier()
    {
        var (signIn, _, pending, browser, _) = Build();

        await signIn.BeginAsync(CancellationToken.None);

        var opened = Assert.Single(browser.Opened);
        var query = System.Web.HttpUtility.ParseQueryString(opened.Query);
        Assert.Equal("/connect/authorize", opened.AbsolutePath);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("flowos-shell-android", query["client_id"]);
        Assert.Equal("https://flowos.in.ua/app-link/callback", query["redirect_uri"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        var kept = pending.Read()!;
        Assert.Equal(kept.State, query["state"]);
        Assert.Equal(FirstPartyPkce.ChallengeOf(kept.CodeVerifier), query["code_challenge"]);
        Assert.DoesNotContain(kept.CodeVerifier, opened.ToString());
    }

    [Fact]
    public async Task Complete_TradesTheCodeWithTheVerifierAndTheDevice_AndStoresTheTokens()
    {
        var (signIn, store, pending, _, server) = Build(_ => ScriptedServer.Tokens("fos_ft_a", "fos_fr_a"));
        await signIn.BeginAsync(CancellationToken.None);
        var waiting = pending.Read()!;

        await signIn.CompleteAsync(CallbackFor(waiting.State), Device, CancellationToken.None);

        var sent = server.Seen.Single();
        Assert.Equal("/connect/token", sent.Path);
        Assert.Contains("grant_type=authorization_code", sent.Body);
        Assert.Contains("code=fos_fc_x", sent.Body);
        Assert.Contains("code_verifier=" + waiting.CodeVerifier, sent.Body);
        Assert.Contains("device_id=0123456789abcdef", sent.Body);
        Assert.Equal("fos_ft_a", store.Current!.AccessToken);
        Assert.Equal("fos_fr_a", store.Current.RefreshToken);
        Assert.Equal(Now.AddHours(1), store.Current.AccessExpiresAtUtc);
        Assert.Null(pending.Read());
    }

    [Fact]
    public async Task Complete_WithAStateThatIsNotTheOneSent_StoresNothingAndSendsNothing()
    {
        var (signIn, store, pending, _, server) = Build(_ => ScriptedServer.Tokens("fos_ft_a", "fos_fr_a"));
        await signIn.BeginAsync(CancellationToken.None);

        var error = await Assert.ThrowsAsync<FirstPartySignInException>(() => signIn.CompleteAsync(CallbackFor("somebody-elses"), Device, CancellationToken.None));

        Assert.Equal("state_mismatch", error.Reason);
        Assert.Empty(server.Seen);
        Assert.Null(store.Current);
        Assert.Null(pending.Read());
    }

    [Fact]
    public async Task Complete_WithNoSignInWaiting_IsRefused()
    {
        var (signIn, _, _, _, server) = Build();

        var error = await Assert.ThrowsAsync<FirstPartySignInException>(() => signIn.CompleteAsync(CallbackFor("x"), Device, CancellationToken.None));

        Assert.Equal("not_waiting", error.Reason);
        Assert.Empty(server.Seen);
    }

    [Fact]
    public async Task Complete_TwiceWithTheSameLink_IsRefusedTheSecondTime()
    {
        var (signIn, _, pending, _, server) = Build(_ => ScriptedServer.Tokens("fos_ft_a", "fos_fr_a"));
        await signIn.BeginAsync(CancellationToken.None);
        var link = CallbackFor(pending.Read()!.State);
        await signIn.CompleteAsync(link, Device, CancellationToken.None);

        await Assert.ThrowsAsync<FirstPartySignInException>(() => signIn.CompleteAsync(link, Device, CancellationToken.None));

        Assert.Single(server.Seen);
    }

    [Theory]
    [InlineData("?error=access_denied&state=S", "refused")]
    [InlineData("?state=S", "no_code")]
    public async Task Complete_WithAnErrorOrNoCode_StoresNothing(string query, string reason)
    {
        var (signIn, store, pending, _, server) = Build();
        await signIn.BeginAsync(CancellationToken.None);
        var link = new Uri("https://flowos.in.ua/app-link/callback" + query.Replace("state=S", "state=" + Uri.EscapeDataString(pending.Read()!.State)));

        var error = await Assert.ThrowsAsync<FirstPartySignInException>(() => signIn.CompleteAsync(link, Device, CancellationToken.None));

        Assert.Equal(reason, error.Reason);
        Assert.Empty(server.Seen);
        Assert.Null(store.Current);
    }

    [Fact]
    public async Task Complete_WhenTheServerRefusesTheCode_StoresNothing()
    {
        var (signIn, store, pending, _, _) = Build(_ => ScriptedServer.Json(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}"));
        await signIn.BeginAsync(CancellationToken.None);

        await Assert.ThrowsAsync<FirstPartyApiException>(() => signIn.CompleteAsync(CallbackFor(pending.Read()!.State), Device, CancellationToken.None));

        Assert.Null(store.Current);
    }

    [Theory]
    [InlineData("https://flowos.in.ua/app-link/callback?code=x&state=y", true)]
    [InlineData("https://flowos.in.ua/s/some-studio", false)]
    [InlineData("https://evil.example/app-link/callback?code=x", false)]
    [InlineData("http://flowos.in.ua/app-link/callback", false)]
    public void IsCallback_RecognisesOnlyTheRegisteredAddress(string link, bool expected)
    {
        var (signIn, _, _, _, _) = Build();

        Assert.Equal(expected, signIn.IsCallback(new Uri(link)));
    }

    [Fact]
    public async Task SignOut_RevokesTheRefreshTokenAndLeavesNothingBehind()
    {
        var (signIn, store, _, _, server) = Build(_ => new HttpResponseMessage(HttpStatusCode.OK));
        await store.WriteAsync(new FirstPartyTokens("fos_ft_a", "fos_fr_a", Now.AddMinutes(30)), CancellationToken.None);

        var ended = await signIn.SignOutAsync(CancellationToken.None);

        Assert.True(ended);
        Assert.Null(store.Current);
        Assert.Equal("/connect/revoke", server.Seen.Single().Path);
        Assert.Contains("token=fos_fr_a", server.Seen.Single().Body);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SignOut_WithNoNetwork_StillClearsTheDevice_AndSaysTheSessionWasNotEnded(bool timedOut)
    {
        var store = new MemoryTokenStore(new FirstPartyTokens("fos_ft_a", "fos_fr_a", Now.AddMinutes(30)));
        var signIn = new FirstPartySignIn(new HttpClient(new Offline(timedOut)), store, new MemoryPendingSignInStore(), new RecordingBrowser(), Options.Default(), new TestClock(Now));

        var ended = await signIn.SignOutAsync(CancellationToken.None);

        Assert.False(ended);
        Assert.Null(store.Current);
    }

    [Fact]
    public async Task AfterASignOut_TheSignInAsksWho_UntilOneSucceeds()
    {
        var (signIn, store, pending, browser, _) = Build(_ => new HttpResponseMessage(HttpStatusCode.OK), _ => ScriptedServer.Tokens("fos_ft_b", "fos_fr_b"));
        await store.WriteAsync(new FirstPartyTokens("fos_ft_a", "fos_fr_a", Now.AddMinutes(30)), CancellationToken.None);
        await signIn.SignOutAsync(CancellationToken.None);

        await signIn.BeginAsync(CancellationToken.None);
        await signIn.BeginAsync(CancellationToken.None);
        await signIn.CompleteAsync(CallbackFor(pending.Read()!.State), Device, CancellationToken.None);
        await signIn.BeginAsync(CancellationToken.None);

        Assert.Equal(["login", "login", null], browser.Opened.Select(a => System.Web.HttpUtility.ParseQueryString(a.Query)["prompt"]));
    }

    private sealed class Offline(bool timedOut) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw (timedOut ? new TaskCanceledException("timeout") : new HttpRequestException("offline"));
    }
}
