// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Client.Http;

// The refresh token was refused or is gone: the person must sign in again. The store has been cleared before this is thrown.
public sealed class FirstPartySignedOutException : Exception
{
    public FirstPartySignedOutException()
        : base("first_party_api.signed_out")
    {
    }

    // The two other standard constructors exist because the BCL exception convention (RCS1194) requires them; only the parameterless one is used.
    public FirstPartySignedOutException(string message)
        : base(message)
    {
    }

    public FirstPartySignedOutException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
