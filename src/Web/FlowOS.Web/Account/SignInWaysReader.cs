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
            Primary: PrimaryOf(user, logins, emailAndPassword));
    }

    /// <summary>A provider's login name as a way in, or null for one that is not a way this rule counts.</summary>
    public static SignInWay? WayOf(string loginProvider) => loginProvider switch
    {
        SocialAuthSchemes.Google => SignInWay.Google,
        SocialAuthSchemes.Facebook => SignInWay.Facebook,
        _ => null,
    };

    /// <summary>
    /// DEC-432 / D52-X63k (#12166) — «основний» is the way the account was created with. The phone key is already never removed, so a
    /// phone-keyed account has none here. A Telegram key says it itself; an e-mail key reads <see cref="FlowOSUser.SignedUpWith"/>, and an
    /// account born before that was recorded is read from what it holds: one provider login and no password is that provider, a password
    /// and no provider login is «E-mail і пароль». Anything else (both providers, or a provider beside a password) is not guessed: the
    /// last-way rule still holds for it.
    /// </summary>
    public static SignInWay? PrimaryOf(FlowOSUser user, IEnumerable<UserLoginInfo> logins, bool emailAndPassword)
    {
        switch (user.KeyKind)
        {
            case AccountKeyKind.Telegram:
                return SignInWay.Telegram;
            case AccountKeyKind.Email when user.SignedUpWith is { } recorded:
                return recorded;
            case AccountKeyKind.Email:
                var providers = logins.Select(l => WayOf(l.LoginProvider)).OfType<SignInWay>().Distinct().ToList();
                return (providers.Count, emailAndPassword) switch
                {
                    (1, false) => providers[0],
                    (0, true) => SignInWay.EmailAndPassword,
                    _ => null,
                };
            default:
                return null;
        }
    }
}
