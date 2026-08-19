// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Account;

public interface IEmailConfirmationMailer
{
    /// Sends the confirm-email link. <paramref name="baseUrl"/> is the absolute origin the link must point
    /// at, passed in by the caller for the same reason as <see cref="IPasswordResetMailer"/>'s: the only
    /// party that knows which host the person is actually on is the request they are on.
    ///
    /// Returns false when the message could not be handed to the transport. Unlike password reset, the
    /// caller here need not hide the outcome from the person (no user-enumeration risk — they just gave
    /// FlowOS this address themselves, seconds ago), but it must still not claim delivery that never
    /// happened.
    Task<bool> SendAsync(string email, string userId, string token, string baseUrl, CancellationToken cancellationToken);
}
