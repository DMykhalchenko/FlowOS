// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using FlowOS.ClientHttp;

namespace FlowOS.App.Auth;

// The state and verifier of a sign-in that has gone to the browser: the system may end the app while the person is there, so they survive a restart. Both are single use and
// worthless without the code, which lives 60 seconds (ADR-0032), so Preferences is enough; the tokens are not here.
internal sealed class ShellPendingSignInStore(IShellKeyValueStore store) : IPendingSignInStore
{
    private const string StateKey = "flowos.signin.state";
    private const string VerifierKey = "flowos.signin.verifier";
    private const string AsksWhoKey = "flowos.signin.askswho";

    public PendingSignIn? Read() =>
        store.Get(StateKey) is { Length: > 0 } state && store.Get(VerifierKey) is { Length: > 0 } verifier ? new PendingSignIn(state, verifier) : null;

    public void Write(PendingSignIn pending)
    {
        store.Set(StateKey, pending.State);
        store.Set(VerifierKey, pending.CodeVerifier);
    }

    public void Clear()
    {
        store.Remove(StateKey);
        store.Remove(VerifierKey);
    }

    public bool AsksWho
    {
        get => store.Get(AsksWhoKey) is { Length: > 0 };
        set
        {
            if (value)
                store.Set(AsksWhoKey, "1");
            else
                store.Remove(AsksWhoKey);
        }
    }
}
