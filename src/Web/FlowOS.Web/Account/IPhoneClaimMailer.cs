// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Account;

public interface IPhoneClaimMailer
{
    /// Sends the letter of DEC-365 to the EMAIL OF THE ACCOUNT that holds the number: «somebody proved +380 •• ••• 12 34 — make it your way in?», with the
    /// two answers as links. <paramref name="baseUrl"/> is the origin the links must point at, passed in by the caller for the reason
    /// <see cref="IPasswordResetMailer"/> gives. Returns false when the letter could not be handed to the transport — the CALLER then does not claim to
    /// have sent one.
    Task<bool> SendAsync(string email, string maskedPhone, string yesLink, string noLink, string baseUrl, CancellationToken cancellationToken);
}
