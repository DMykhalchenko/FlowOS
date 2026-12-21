// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Web.Account;

// #8450. The confirmed-email page names the address it just confirmed (boards VerifyEmail / DeskVerifyEmail),
// and the page is anonymous. A raw `?address=` would let anyone put any string, or anyone else's address, in a
// sentence that says «this is now bound to your account»; so the confirm endpoint — which has just proven
// which account the link belongs to — seals the address, and the page can only show what it can open.
// Short-lived so a link kept in a browser history stops carrying the address after a quarter of an hour.
internal static class VerifiedEmailAddress
{
    internal const string QueryKey = "address";

    private const string Purpose = "FlowOS.Account.VerifiedEmailAddress.v1";

    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    internal static string Seal(IDataProtectionProvider dataProtection, string address) =>
        dataProtection.CreateProtector(Purpose).ToTimeLimitedDataProtector().Protect(address, Lifetime);

    internal static string? Open(IDataProtectionProvider dataProtection, string? sealedAddress)
    {
        if (string.IsNullOrEmpty(sealedAddress))
            return null;

        try
        {
            return dataProtection.CreateProtector(Purpose).ToTimeLimitedDataProtector().Unprotect(sealedAddress);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
