// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Account;

/// <summary>DEC-432 ruling B (#12166) — the letter with the code that proves an address added to a Telegram-keyed account.</summary>
public interface IEmailAddCodeMailer
{
    /// <returns>false when the letter did not leave (no transport configured, or the transport refused it).</returns>
    Task<bool> SendAsync(string email, string code, CancellationToken cancellationToken);
}
