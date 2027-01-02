// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Security.Claims;
using System.Text;
using FlowOS.App.Auth;
using FlowOS.App.PlatformServices;
using FlowOS.ClientHttp;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.App;

public sealed class ShellSessionTests
{
    private static readonly Guid Actor = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid DeviceSession = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private const string TokenAnswer = "{\"access_token\":\"access-1\",\"refresh_token\":\"refresh-1\",\"expires_in\":3600}";

    private sealed class Rig
    {
        public MemorySecrets Secrets { get; } = new();

        public RecordingBrowser Browser { get; } = new();

        public RecordingIdentity Identity { get; } = new();

        public Func<ShellMe> Me { get; set; } = () => new ShellMe(Actor, DeviceSession);

        public Func<HttpRequestMessage, HttpResponseMessage> Server { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(TokenAnswer, Encoding.UTF8, "application/json") };

        public List<string> Posted { get; } = [];

        public Action<string>? Observe { get; set; }

        public ShellTokenStore Tokens => new(Secrets);

        public ShellSession Build()
        {
            var options = new FirstPartyHttpOptions();
            var http = new HttpClient(new StubHandler(request =>
            {
                Posted.Add(request.RequestUri!.AbsolutePath);
                Observe?.Invoke(request.RequestUri!.AbsolutePath);
                return Server(request);
            }));
            var signIn = new FirstPartySignIn(http, Tokens, new ShellPendingSignInStore(Pending), Browser, Options.Create(options), TimeProvider.System);
            return new ShellSession(signIn, new FakeMe(this), Identity, Tokens, new FirstPartyDevice("device-1", "Pixel"), Push, Flags);
        }

        public RecordingPush Push { get; } = new();

        public ShellReleaseFlagGate Flags { get; } = new();

        public DictionaryStore Pending { get; } = new();

        public string StateSent => System.Web.HttpUtility.ParseQueryString(Browser.Opened.Single().Query)["state"]!;
    }

    private sealed class FakeMe(Rig rig) : IShellMe
    {
        public Task<ShellMe> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(rig.Me());
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));
    }

    private sealed class RecordingBrowser : ISignInBrowser
    {
        public List<Uri> Opened { get; } = [];

        public Task OpenAsync(Uri address, CancellationToken cancellationToken)
        {
            Opened.Add(address);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingPush : IShellPush
    {
        public List<string> Calls { get; } = [];

        public Action<string>? OnCall { get; set; }

        public Task Answer { get; set; } = Task.CompletedTask;

        public Task SignedInAsync(CancellationToken cancellationToken)
        {
            Calls.Add("signed-in");
            OnCall?.Invoke("signed-in");
            return Answer;
        }

        public Task SigningOutAsync(CancellationToken cancellationToken)
        {
            Calls.Add("signing-out");
            OnCall?.Invoke("signing-out");
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingIdentity : IShellIdentity
    {
        public ClaimsPrincipal? User { get; private set; }

        public int SignOuts { get; private set; }

        public void SignIn(ClaimsPrincipal user) => User = user;

        public void SignOut()
        {
            User = null;
            SignOuts++;
        }
    }

    private static Uri Callback(string query) => new("https://flowos.in.ua/app-link/callback?" + query);

    [Fact]
    public async Task Begin_OpensTheSystemBrowserOnTheAuthorizeAddress_WithPkceAndTheStateItWillCheck()
    {
        var rig = new Rig();

        await rig.Build().BeginAsync(CancellationToken.None);

        var opened = Assert.Single(rig.Browser.Opened);
        Assert.Equal("/connect/authorize", opened.AbsolutePath);
        var query = System.Web.HttpUtility.ParseQueryString(opened.Query);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("flowos-shell-android", query["client_id"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal("https://flowos.in.ua/app-link/callback", query["redirect_uri"]);
        Assert.False(string.IsNullOrEmpty(query["state"]));
    }

    [Fact]
    public async Task TheAnswerOfTheSignIn_SignsThePersonIn_AndKeepsTheTokensInTheStore()
    {
        var rig = new Rig();
        var session = rig.Build();
        await session.BeginAsync(CancellationToken.None);

        var handled = await session.TryHandleLinkAsync(Callback($"code=abc&state={rig.StateSent}"), CancellationToken.None);

        Assert.True(handled);
        Assert.Null(session.LastError);
        Assert.True(rig.Identity.User!.Identity!.IsAuthenticated);
        Assert.Equal(Actor.ToString(), rig.Identity.User.FindFirst(ShellSession.ActorClaim)!.Value);
        Assert.Equal("refresh-1", (await rig.Tokens.ReadAsync(CancellationToken.None))!.RefreshToken);
        Assert.Contains("/connect/token", rig.Posted);
    }

    // #14130 — the server says with the person whether their schedule may be kept on the phone.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheAnswerAboutThePerson_SaysWhetherTheScheduleMayBeKept(bool may)
    {
        var rig = new Rig { Me = () => new ShellMe(Actor, DeviceSession, may) };
        rig.Flags.SavedSchedule = !may;
        var session = rig.Build();
        await session.BeginAsync(CancellationToken.None);

        await session.TryHandleLinkAsync(Callback($"code=abc&state={rig.StateSent}"), CancellationToken.None);

        Assert.Equal(may, rig.Flags.SavedSchedule);
    }

    [Theory]
    [InlineData(",\"saved_schedule\":true", true)]
    [InlineData(",\"saved_schedule\":false", false)]
    [InlineData("", false)]
    public async Task AnOlderServer_ThatDoesNotSay_MeansNo(string said, bool expected)
    {
        using var http = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{{\"actor_id\":\"{Actor}\",\"device_id\":\"{DeviceSession}\"{said}}}", Encoding.UTF8, "application/json") })) { BaseAddress = new Uri("https://flowos.in.ua") };

        Assert.Equal(new ShellMe(Actor, DeviceSession, expected), await new HttpShellMe(http).ReadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ALinkToAPageOfTheApp_IsNotTheSignInsAnswer_AndNothingChanges()
    {
        var rig = new Rig();
        var session = rig.Build();
        await session.BeginAsync(CancellationToken.None);

        var handled = await session.TryHandleLinkAsync(new Uri("https://flowos.in.ua/classes"), CancellationToken.None);

        Assert.False(handled);
        Assert.Empty(rig.Posted);
        Assert.Null(rig.Identity.User);
    }

    [Fact]
    public async Task AnAnswerWithAnotherState_IsHandledAndRefused_AndNoCodeIsTraded()
    {
        var rig = new Rig();
        var session = rig.Build();
        await session.BeginAsync(CancellationToken.None);

        var handled = await session.TryHandleLinkAsync(Callback("code=abc&state=somebody-elses"), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal("state_mismatch", session.LastError);
        Assert.Empty(rig.Posted);
        Assert.Null(rig.Identity.User);
        Assert.Null(await rig.Tokens.ReadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AnAnswerThePersonRefused_SaysSo_AndSignsNobodyIn()
    {
        var rig = new Rig();
        var session = rig.Build();
        await session.BeginAsync(CancellationToken.None);

        await session.TryHandleLinkAsync(Callback($"error=access_denied&state={rig.StateSent}"), CancellationToken.None);

        Assert.Equal("refused", session.LastError);
        Assert.Null(rig.Identity.User);
    }

    [Fact]
    public async Task AnAnswerWithNoSignInWaiting_IsHandledAndRefused()
    {
        var rig = new Rig();

        var handled = await rig.Build().TryHandleLinkAsync(Callback("code=abc&state=x"), CancellationToken.None);

        Assert.True(handled);
        Assert.Null(rig.Identity.User);
    }

    [Fact]
    public async Task AServerThatCannotBeReached_IsNamedNetwork_AndSignsNobodyIn()
    {
        var rig = new Rig { Server = _ => throw new HttpRequestException("no route") };
        var session = rig.Build();
        await session.BeginAsync(CancellationToken.None);

        await session.TryHandleLinkAsync(Callback($"code=abc&state={rig.StateSent}"), CancellationToken.None);

        Assert.Equal("network", session.LastError);
        Assert.Null(rig.Identity.User);
    }

    [Fact]
    public async Task ATokenTradeTheServerRefuses_IsNamedServer_AndKeepsNothing()
    {
        var rig = new Rig { Server = _ => new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{\"error\":\"invalid_grant\"}", Encoding.UTF8, "application/json") } };
        var session = rig.Build();
        await session.BeginAsync(CancellationToken.None);

        await session.TryHandleLinkAsync(Callback($"code=abc&state={rig.StateSent}"), CancellationToken.None);

        Assert.Equal("server", session.LastError);
        Assert.Null(rig.Identity.User);
        Assert.Null(await rig.Tokens.ReadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AnAnswer_WhoseIdentityRequestTimesOut_IsNamedNetwork_AndDoesNotThrow()
    {
        var rig = new Rig { Me = () => throw new TaskCanceledException("timeout") };
        var session = rig.Build();
        await session.BeginAsync(CancellationToken.None);

        await session.TryHandleLinkAsync(Callback($"code=abc&state={rig.StateSent}"), CancellationToken.None);

        Assert.Equal("network", session.LastError);
        Assert.Null(rig.Identity.User);
    }

    [Fact]
    public async Task AnAnswer_ThatIsRefusedRightAfterTheTrade_EndsSignedOut()
    {
        var rig = new Rig { Me = () => throw new FirstPartySignedOutException() };
        var session = rig.Build();
        await session.BeginAsync(CancellationToken.None);

        await session.TryHandleLinkAsync(Callback($"code=abc&state={rig.StateSent}"), CancellationToken.None);

        Assert.Equal("signed_out", session.LastError);
        Assert.Null(rig.Identity.User);
        Assert.Equal(1, rig.Identity.SignOuts);
    }

    [Theory]
    [InlineData(typeof(System.Text.Json.JsonException))]
    [InlineData(typeof(KeyNotFoundException))]
    public async Task AnAnswer_WhoseIdentityBodyIsNotWhatTheContractSays_IsNamedFailed_AndDoesNotThrow(Type thrown)
    {
        var rig = new Rig { Me = () => throw (Exception)Activator.CreateInstance(thrown)! };
        var session = rig.Build();
        await session.BeginAsync(CancellationToken.None);

        await session.TryHandleLinkAsync(Callback($"code=abc&state={rig.StateSent}"), CancellationToken.None);

        Assert.Equal("failed", session.LastError);
        Assert.Null(rig.Identity.User);
    }

    [Fact]
    public async Task AnAnswer_CancelledByTheCaller_StillCancels()
    {
        var rig = new Rig();
        var session = rig.Build();
        await session.BeginAsync(CancellationToken.None);
        using var cts = new CancellationTokenSource();
        rig.Me = () =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            session.TryHandleLinkAsync(Callback($"code=abc&state={rig.StateSent}"), cts.Token));
    }

    [Fact]
    public async Task AtLaunch_WithNoTokens_NothingIsAskedAndNobodyIsSignedIn()
    {
        var rig = new Rig { Me = () => throw new InvalidOperationException("must not be asked") };

        await rig.Build().RestoreAsync(CancellationToken.None);

        Assert.Null(rig.Identity.User);
        Assert.Equal(0, rig.Identity.SignOuts);
    }

    [Fact]
    public async Task AtLaunch_WithTokens_ThePersonIsAskedForAndSignedIn()
    {
        var rig = new Rig();
        await rig.Tokens.WriteAsync(new FirstPartyTokens("a", "r", DateTimeOffset.MaxValue), CancellationToken.None);

        await rig.Build().RestoreAsync(CancellationToken.None);

        Assert.Equal(Actor.ToString(), rig.Identity.User!.FindFirst(ShellSession.ActorClaim)!.Value);
    }

    // The push service can take many seconds over a token: the first screen and the link that opened the app do not wait for it, and its failure is not the session's.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AtLaunch_APushServiceThatIsSlowOrFails_HoldsNothingBack(bool fails)
    {
        var rig = new Rig();
        rig.Push.Answer = fails ? Task.FromException(new InvalidOperationException("push")) : new TaskCompletionSource().Task;
        await rig.Tokens.WriteAsync(new FirstPartyTokens("a", "r", DateTimeOffset.MaxValue), CancellationToken.None);
        var session = rig.Build();

        await session.RestoreAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.NotNull(rig.Identity.User);
        Assert.Null(session.LastError);
        Assert.Equal(["signed-in"], rig.Push.Calls);
    }

    [Fact]
    public async Task AtLaunch_ARefusedRefresh_SignsThePersonOut()
    {
        var rig = new Rig { Me = () => throw new FirstPartySignedOutException() };
        await rig.Tokens.WriteAsync(new FirstPartyTokens("a", "r", DateTimeOffset.MaxValue), CancellationToken.None);

        await rig.Build().RestoreAsync(CancellationToken.None);

        Assert.Null(rig.Identity.User);
        Assert.Equal(1, rig.Identity.SignOuts);
    }

    // The start page shows no «Sign in» while this is true (#13846).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UntilTheLaunchIsAnswered_ItIsNotKnownWhoThePersonIs(bool signedInBefore)
    {
        ShellSession? session = null;
        bool? whileAsked = null;
        var rig = new Rig();
        var answered = rig.Me;
        rig = new Rig
        {
            Me = () =>
            {
                whileAsked = session!.Asking;
                return answered();
            }
        };
        if (signedInBefore)
            await rig.Tokens.WriteAsync(new FirstPartyTokens("a", "r", DateTimeOffset.MaxValue), CancellationToken.None);
        session = rig.Build();
        bool? told = null;
        session.Changed += () => told = session.Asking;
        Assert.True(session.Asking);

        await session.RestoreAsync(CancellationToken.None);

        Assert.Equal(signedInBefore ? true : null, whileAsked);
        Assert.False(told);
    }

    [Fact]
    public async Task AtLaunch_NoNetwork_KeepsTheTokens_AndDoesNotSignThePersonOut()
    {
        var rig = new Rig { Me = () => throw new HttpRequestException("offline") };
        await rig.Tokens.WriteAsync(new FirstPartyTokens("a", "r", DateTimeOffset.MaxValue), CancellationToken.None);
        var session = rig.Build();

        await session.RestoreAsync(CancellationToken.None);

        Assert.Equal("network", session.LastError);
        Assert.True(session.RestoreUnanswered);
        Assert.Equal(0, rig.Identity.SignOuts);
        Assert.NotNull(await rig.Tokens.ReadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AtLaunch_ATimeout_IsNoNetwork_AndDoesNotEndTheLaunch()
    {
        var rig = new Rig { Me = () => throw new TaskCanceledException("timeout") };
        await rig.Tokens.WriteAsync(new FirstPartyTokens("a", "r", DateTimeOffset.MaxValue), CancellationToken.None);
        var session = rig.Build();

        await session.RestoreAsync(CancellationToken.None);

        Assert.Equal("network", session.LastError);
        Assert.True(session.RestoreUnanswered);
    }

    [Fact]
    public async Task ARetriedRestore_ThatIsAnswered_SignsThePersonIn_AndAsksNothingMore()
    {
        var answers = false;
        var rig = new Rig();
        var answered = rig.Me;
        rig = new Rig { Me = () => answers ? answered() : throw new HttpRequestException("offline") };
        await rig.Tokens.WriteAsync(new FirstPartyTokens("a", "r", DateTimeOffset.MaxValue), CancellationToken.None);
        var session = rig.Build();
        await session.RestoreAsync(CancellationToken.None);
        Assert.Null(rig.Identity.User);

        answers = true;
        await session.RestoreAsync(CancellationToken.None);

        Assert.NotNull(rig.Identity.User);
        Assert.False(session.RestoreUnanswered);
        Assert.Null(session.LastError);
    }

    [Fact]
    public async Task AtLaunch_AFailureNobodyListed_DoesNotEndTheLaunch()
    {
        var rig = new Rig { Me = () => throw new InvalidCastException("unexpected") };
        await rig.Tokens.WriteAsync(new FirstPartyTokens("a", "r", DateTimeOffset.MaxValue), CancellationToken.None);
        var session = rig.Build();

        await session.RestoreAsync(CancellationToken.None);

        Assert.Equal("failed", session.LastError);
    }

    [Fact]
    public async Task SignOut_LeavesNothingThatWorks_EvenWhenTheServerCannotBeReached()
    {
        var rig = new Rig { Server = _ => throw new HttpRequestException("offline") };
        await rig.Tokens.WriteAsync(new FirstPartyTokens("a", "r", DateTimeOffset.MaxValue), CancellationToken.None);

        var endedOnServer = await rig.Build().SignOutAsync(CancellationToken.None);

        Assert.False(endedOnServer);
        Assert.Null(await rig.Tokens.ReadAsync(CancellationToken.None));
        Assert.Equal(1, rig.Identity.SignOuts);
    }

    [Fact]
    public async Task SignOut_RevokesTheRefreshTokenOnTheServer()
    {
        var rig = new Rig { Server = _ => new HttpResponseMessage(HttpStatusCode.OK) };
        await rig.Tokens.WriteAsync(new FirstPartyTokens("a", "r", DateTimeOffset.MaxValue), CancellationToken.None);

        var endedOnServer = await rig.Build().SignOutAsync(CancellationToken.None);

        Assert.True(endedOnServer);
        Assert.Contains("/connect/revoke", rig.Posted);
    }

    [Fact]
    public async Task TheAnswerOfTheSignIn_TellsThePushRegistrationThePersonIsIn()
    {
        var rig = new Rig();
        var session = rig.Build();
        await session.BeginAsync(CancellationToken.None);

        await session.TryHandleLinkAsync(Callback($"code=abc&state={rig.StateSent}"), CancellationToken.None);

        Assert.Equal(["signed-in"], rig.Push.Calls);
    }

    [Fact]
    public async Task AtLaunch_ARestoredPerson_IsRegisteredForPush_AndARefusedOneIsNot()
    {
        var restored = new Rig();
        await restored.Tokens.WriteAsync(new FirstPartyTokens("a", "r", DateTimeOffset.MaxValue), CancellationToken.None);
        await restored.Build().RestoreAsync(CancellationToken.None);

        var refused = new Rig { Me = () => throw new FirstPartySignedOutException() };
        await refused.Tokens.WriteAsync(new FirstPartyTokens("a", "r", DateTimeOffset.MaxValue), CancellationToken.None);
        await refused.Build().RestoreAsync(CancellationToken.None);

        Assert.Equal(["signed-in"], restored.Push.Calls);
        Assert.Empty(refused.Push.Calls);
    }

    [Fact]
    public async Task SignOut_RemovesThePushTokenBeforeTheSessionIsEnded()
    {
        var rig = new Rig { Server = _ => new HttpResponseMessage(HttpStatusCode.OK) };
        await rig.Tokens.WriteAsync(new FirstPartyTokens("a", "r", DateTimeOffset.MaxValue), CancellationToken.None);
        var order = new List<string>();
        rig.Push.OnCall = order.Add;
        rig.Observe = order.Add;

        await rig.Build().SignOutAsync(CancellationToken.None);

        Assert.Equal(["signing-out", "/connect/revoke"], order);
    }
}
