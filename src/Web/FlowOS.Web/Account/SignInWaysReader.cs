// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Ports;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

/// <summary>
/// DEC-295 item 1 (#7538) — reads the facts of one person's ways to sign in into <see cref="SignInWays"/>, so every door that removes one asks the
/// same question: the Google and Facebook unlink, the passkey removal and the Telegram disconnect. Each used to count its own subset, which is how the
/// Telegram binding stayed removable while it was the only way in.
/// </summary>
internal static class SignInWaysReader
{
    public static async Task<SignInWays> ReadAsync(
        UserManager<FlowOSUser> userManager,
        FlowOSUser user,
        IPlatformTelegramBindingRepository telegramBindings,
        CancellationToken cancellationToken)
    {
        var logins = await userManager.GetLoginsAsync(user);

        var passkeys = 0;
        try
        {
            passkeys = (await userManager.GetPasskeysAsync(user)).Count;
        }
        catch (NotSupportedException)
        {
            // A store without passkeys holds none.
        }

        var telegram = await telegramBindings.HasActiveBindingAsync(PlatformActorId.From(user.Id), cancellationToken);

        // The password door needs both an address and a password; a password alone opens nothing.
        var emailAndPassword = !string.IsNullOrWhiteSpace(user.Email) && await userManager.HasPasswordAsync(user);

        return new SignInWays(
            PhoneConfirmed: user.PhoneNumberConfirmed,
            Passkeys: passkeys,
            Telegram: telegram,
            Google: logins.Any(l => l.LoginProvider == SocialAuthSchemes.Google),
            Facebook: logins.Any(l => l.LoginProvider == SocialAuthSchemes.Facebook),
            EmailAndPassword: emailAndPassword,
            Primary: user.KeyKind == AccountKeyKind.Telegram ? SignInWay.Telegram : null);
    }
}
