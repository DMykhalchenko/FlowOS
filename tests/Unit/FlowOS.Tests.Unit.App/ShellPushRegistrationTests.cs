// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;
using FlowOS.App.PlatformServices;
using FlowOS.ClientHttp;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// net11 3.7 (#11872) — the server's record of this device's push token follows the person: put when signed in, replaced when the system rotates it, removed at sign-out.
public sealed class ShellPushRegistrationTests
{
    private sealed class Source : IShellPushTokenSource
    {
        public string? Token { get; set; } = "token-1";

        public event Action<string>? TokenChanged;

        // A push service that has not answered yet, and that hears no cancellation.
        public TaskCompletionSource<string?>? Slow { get; set; }

        public Task<string?> GetTokenAsync(CancellationToken cancellationToken) => Slow?.Task ?? Task.FromResult(Token);

        public void Rotate(string token) => TokenChanged?.Invoke(token);
    }

    private sealed class Server : IShellPushTokens
    {
        public List<string> Calls { get; } = [];

        public Exception? Throws { get; set; }

        public Task PutAsync(string provider, string token, CancellationToken cancellationToken)
        {
            Calls.Add($"put {provider} {token}");
            return Throws is null ? Task.CompletedTask : Task.FromException(Throws);
        }

        public Task DeleteAsync(CancellationToken cancellationToken)
        {
            Calls.Add("delete");
            return Throws is null ? Task.CompletedTask : Task.FromException(Throws);
        }
    }

    private readonly Source _source = new();
    private readonly Server _server = new();

    private ShellPushRegistration Build() => new(_source, _server);

    [Fact]
    public async Task WhenAPersonSignsIn_TheTokenIsPutAsAnFcmToken()
    {
        using var push = Build();

        await push.SignedInAsync(CancellationToken.None);

        Assert.Equal(["put fcm token-1"], _server.Calls);
    }

    [Fact]
    public async Task WithoutAToken_NothingIsSent()
    {
        _source.Token = null;
        using var push = Build();

        await push.SignedInAsync(CancellationToken.None);

        Assert.Empty(_server.Calls);
    }

    [Fact]
    public async Task ARotatedToken_ReplacesTheOldOne_WhileAPersonIsSignedIn()
    {
        using var push = Build();
        await push.SignedInAsync(CancellationToken.None);

        _source.Rotate("token-2");
        await WaitForAsync(() => _server.Calls.Count == 2);

        Assert.Equal(["put fcm token-1", "put fcm token-2"], _server.Calls);
    }

    [Fact]
    public async Task ARotatedToken_IsNotSent_WhenNobodyIsSignedIn()
    {
        using var push = Build();

        _source.Rotate("token-2");
        await Task.Delay(50);

        Assert.Empty(_server.Calls);
    }

    [Fact]
    public async Task AfterSignOut_ARotatedToken_IsNotSent()
    {
        using var push = Build();
        await push.SignedInAsync(CancellationToken.None);
        await push.SigningOutAsync(CancellationToken.None);

        _source.Rotate("token-2");
        await Task.Delay(50);

        Assert.Equal(["put fcm token-1", "delete"], _server.Calls);
    }

    // #13834
    [Fact]
    public async Task SigningOut_DoesNotWaitForAPushServiceThatDoesNotAnswer_AndALateTokenIsNotSent()
    {
        _source.Slow = new TaskCompletionSource<string?>();
        using var push = Build();
        var registering = push.SignedInAsync(CancellationToken.None);

        await push.SigningOutAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        await registering.WaitAsync(TimeSpan.FromSeconds(5));
        _source.Slow.SetResult("late");
        await Task.Delay(50);

        Assert.Equal(["delete"], _server.Calls);
    }

    [Fact]
    public async Task SigningOutWithoutHavingSignedIn_AsksNothingOfTheServer()
    {
        using var push = Build();

        await push.SigningOutAsync(CancellationToken.None);

        Assert.Empty(_server.Calls);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task AFailureOfTheServer_DoesNotFailTheSignInOrTheSignOut(Exception failure)
    {
        _server.Throws = failure;
        using var push = Build();

        await push.SignedInAsync(CancellationToken.None);
        await push.SigningOutAsync(CancellationToken.None);

        Assert.Equal(["put fcm token-1", "delete"], _server.Calls);
    }

    public static TheoryData<Exception> Failures() => new()
    {
        new HttpRequestException("offline"),
        new FirstPartySignedOutException(),
        new TaskCanceledException(),
    };

    [Fact]
    public async Task ADisposedRegistration_StopsListeningToTheSource()
    {
        var push = Build();
        await push.SignedInAsync(CancellationToken.None);
        push.Dispose();

        _source.Rotate("token-2");
        await Task.Delay(50);

        Assert.Equal(["put fcm token-1"], _server.Calls);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
            await Task.Delay(20);
    }
}
