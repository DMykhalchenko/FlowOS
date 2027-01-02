// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.ClientHttp;

// The state and verifier of a sign-in that has left for the browser. The system may end the app while the person is in the browser, so the shell can keep these across a
// restart; they are single-use and worthless without the code, which lives 60 seconds.
public sealed record PendingSignIn(string State, string CodeVerifier);

public interface IPendingSignInStore
{
    PendingSignIn? Read();

    void Write(PendingSignIn pending);

    void Clear();

    // The person signed out on this device: the next sign-in asks who is there, whoever the browser still remembers. It survives a restart and ends with a sign-in that succeeded.
    bool AsksWho { get; set; }
}
