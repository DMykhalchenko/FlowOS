// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.ClientHttp;

// The sign-in did not complete: the person came back with an error, the state did not match the one sent, or no sign-in was waiting. Nothing is stored.
public sealed class FirstPartySignInException : Exception
{
    public FirstPartySignInException(string reason)
        : base($"first_party_api.sign_in_{reason}")
    {
        Reason = reason;
    }

    // The two other standard constructors exist because the BCL exception convention (RCS1194) requires them; only the reason one is used.
    public FirstPartySignInException()
        : this("failed")
    {
    }

    public FirstPartySignInException(string message, Exception innerException)
        : base(message, innerException)
    {
        Reason = "failed";
    }

    public string Reason { get; } = "failed";
}
