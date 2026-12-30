// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;
using FlowOS.ClientHttp;

namespace FlowOS.App.PlatformServices;

// Keeps the server's record of this device's push token true (net11 3.7, #11872): registered when a person is signed in, replaced when the system rotates it, removed before
// sign-out. The token is the shell's secret and is never logged. This only registers; it asks for no notification permission and shows nothing — whether the person is
// reached at all is the consent rule of the product, not of this class.
internal sealed class ShellPushRegistration : IShellPush, IDisposable
{
    public const string FcmProvider = "fcm";

    private readonly IShellPushTokenSource _source;
    private readonly IShellPushTokens _server;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _signedIn;
    // The registration in flight: a sign-out ends it instead of waiting for a push service that may never answer (#13834).
    private CancellationTokenSource? _registering;

    public ShellPushRegistration(IShellPushTokenSource source, IShellPushTokens server)
    {
        _source = source;
        _server = server;
        _source.TokenChanged += OnTokenChanged;
    }

    public async Task SignedInAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _signedIn = true;
            using var registering = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _registering = registering;
            // The source may not hear the cancellation (the push service's own call has none), so the wait for it does.
            if (await _source.GetTokenAsync(registering.Token).WaitAsync(registering.Token).ConfigureAwait(false) is { Length: > 0 } token)
                await TryAsync(() => _server.PutAsync(FcmProvider, token, registering.Token)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The person signed out meanwhile: there is nobody to register the token for.
        }
        finally
        {
            Interlocked.Exchange(ref _registering, null);
            _gate.Release();
        }
    }

    public async Task SigningOutAsync(CancellationToken cancellationToken)
    {
        StopRegistering();
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_signedIn)
                return;

            _signedIn = false;
            await TryAsync(() => _server.DeleteAsync(cancellationToken)).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void StopRegistering()
    {
        try
        {
            Interlocked.Exchange(ref _registering, null)?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // It has just ended by itself.
        }
    }

    public void Dispose()
    {
        _source.TokenChanged -= OnTokenChanged;
        _gate.Dispose();
    }

    // Raised from the operating system's thread: nothing here may throw into it.
    private async void OnTokenChanged(string token)
    {
        try
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_signedIn && token.Length > 0)
                    await TryAsync(() => _server.PutAsync(FcmProvider, token, CancellationToken.None)).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (ObjectDisposedException)
        {
            // The registration was disposed while the system was handing out a string: there is nobody to register it for.
        }
    }

    // A network or a server answer must not fail the sign-in or the sign-out: the next sign-in, launch or rotation registers again, and an expired session is removed
    // on the server with the session itself.
    private static async Task TryAsync(Func<Task> call)
    {
        try
        {
            await call().ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
        }
        catch (FirstPartyApiException)
        {
        }
        catch (FirstPartySignedOutException)
        {
        }
        catch (OperationCanceledException)
        {
        }
    }
}
