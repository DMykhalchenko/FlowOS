// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Account;

public interface IPasswordResetMailer
{
    /// Sends the reset link. <paramref name="baseUrl"/> is the absolute origin the link must point at,
    /// passed in by the caller rather than resolved here: the only party that knows which host the person
    /// is actually on is the request they are on, and a reset link to the wrong origin is a dead link.
    ///
    /// Returns false when the message could not be handed to the transport. The CALLER must not turn that
    /// into a different answer for the user — the page says "if that address exists, a link is on its way"
    /// either way, to avoid disclosing which addresses are registered — but it must not record a send that
    /// did not happen, because "the client says they never got it" is otherwise unanswerable.
    Task<bool> SendAsync(string email, string token, string baseUrl, CancellationToken cancellationToken);
}
