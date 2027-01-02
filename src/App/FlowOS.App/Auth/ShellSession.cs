// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.App.PlatformServices;
using FlowOS.ClientHttp;

namespace FlowOS.App.Auth;

// The shell's sign-in, from the button to the person the components see (net11 3.6, ADR-0032). Layer 1 (FirstPartySignIn) does the protocol; this is what the app does around it:
// opens the browser, takes the link that comes back, asks the server who the tokens are, tells the components, and signs out.
internal sealed class ShellSession(FirstPartySignIn signIn, IShellMe me, IShellIdentity identity, IFirstPartyTokenStore tokens, FirstPartyDevice device, IShellPush push, ShellReleaseFlagGate flags)
{
    // The claim the library reads for the signed-in person (FlowClaimTypes.PlatformActorId, internal to the library).
    public const string ActorClaim = "platform_actor_id";

    public const string AuthenticationType = "FlowOSFirstParty";

    // The reason the last attempt did not sign the person in, or null: «refused», «state_mismatch», «no_code», «not_waiting», «network», «server».
    public string? LastError { get; private set; }

    // The person signed in before and the server could not be asked whether they still are. It is not «signed out»: the screen offers to ask again, not to sign in.
    public bool RestoreUnanswered { get; private set; }

    // Nobody has asked yet, or the answer is on its way: the start page must not invite to a sign-in a person who is signed in.
    public bool Asking { get; private set; } = true;

    public event Action? Changed;

    public Task BeginAsync(CancellationToken cancellationToken)
    {
        LastError = null;
        return signIn.BeginAsync(cancellationToken);
    }

    // True when the link was the sign-in's answer (handled here, even when it failed), false when it is a link to a page of the app.
    public async Task<bool> TryHandleLinkAsync(Uri link, CancellationToken cancellationToken)
    {
        if (!signIn.IsCallback(link))
            return false;

        try
        {
            await signIn.CompleteAsync(link, device, cancellationToken).ConfigureAwait(false);
            await LoadIdentityAsync(cancellationToken).ConfigureAwait(false);
            _ = RegisterPushAsync();
            LastError = null;
            RestoreUnanswered = false;
        }
        catch (FirstPartySignInException e)
        {
            LastError = e.Reason;
        }
        catch (FirstPartyApiException)
        {
            LastError = "server";
        }
        catch (FirstPartySignedOutException)
        {
            identity.SignOut();
            LastError = "signed_out";
        }
        catch (HttpRequestException)
        {
            LastError = "network";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient reports a timeout as a cancellation the caller did not ask for.
            LastError = "network";
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The link is handled from an async void: whatever nobody listed (a body that is not what ADR-0032 says) must not end the app.
            LastError = "failed";
        }

        Changed?.Invoke();
        return true;
    }

    // At launch: tokens in the store mean a person signed in before; the server says whether they still are. A refusal is «signed out», a network failure is neither: the
    // tokens stay, and the next launch asks again.
    public async Task RestoreAsync(CancellationToken cancellationToken)
    {
        Asking = true;
        RestoreUnanswered = false;
        LastError = null;
        Changed?.Invoke();
        try
        {
            if (await tokens.ReadAsync(cancellationToken).ConfigureAwait(false) is not null)
            {
                await LoadIdentityAsync(cancellationToken).ConfigureAwait(false);
                _ = RegisterPushAsync();
            }
        }
        catch (FirstPartySignedOutException)
        {
            identity.SignOut();
        }
        catch (HttpRequestException)
        {
            LastError = "network";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient reports a timeout as a cancellation the caller did not ask for.
            LastError = "network";
        }
        catch (FirstPartyApiException)
        {
            LastError = "server";
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // A launch must not end on a restore that failed in a way nobody listed: the person is left signed out and can sign in again.
            LastError = "failed";
        }

        RestoreUnanswered = LastError is "network" or "server";
        Asking = false;
        Changed?.Invoke();
    }

    // The device is signed out whether or not the server could be reached. False means the session lives on the server until it expires or the person ends it under «My devices».
    public async Task<bool> SignOutAsync(CancellationToken cancellationToken)
    {
        await push.SigningOutAsync(cancellationToken).ConfigureAwait(false);
        var endedOnServer = await signIn.SignOutAsync(cancellationToken).ConfigureAwait(false);
        identity.SignOut();
        LastError = null;
        RestoreUnanswered = false;
        Changed?.Invoke();
        return endedOnServer;
    }

    // Behind the person, never before them: the push service can take many seconds to hand out a token, and the first screen and the link that opened the app must not wait for it (#13825).
    // A failure is let go: the next launch, sign-in or rotation of the token registers again.
    private async Task RegisterPushAsync() =>
        await push.SignedInAsync(CancellationToken.None).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

    private async Task LoadIdentityAsync(CancellationToken cancellationToken)
    {
        var who = await me.ReadAsync(cancellationToken).ConfigureAwait(false);
        flags.SavedSchedule = who.SavedSchedule;
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ActorClaim, who.ActorId.ToString()), new Claim(ClaimTypes.NameIdentifier, who.ActorId.ToString())],
            AuthenticationType));
        identity.SignIn(principal);
    }
}
