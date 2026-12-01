// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Telegram.Application;

namespace FlowOS.Web.Account;

// #11882 (D32-Y1) — the line «Інші способи · …» of the sign-in door names exactly the ways the sheet «Інші способи» shows on this build, in the sheet's order
// (Telegram, Google, Facebook, e-mail); a way that is off drops out. The line used to be two fixed texts, which named Telegram where it is off and never Facebook.
// The one rule of «is Telegram offered» lives here so the sheet and the line cannot disagree.
internal static class SignInWaysLine
{
    public static bool TelegramOffered(PlatformTelegramBotOptions bot, IReleaseFlagGate gate)
        => bot.IsConfigured && gate.IsEnabled(ReleaseFlags.AccountTelegramSignIn);

    // `format` is «Інші способи · {0}»; `email` is the localized name of the e-mail way. The e-mail way is always offered.
    public static string Build(string format, bool telegram, bool google, bool facebook, string email)
    {
        List<string> ways = [];
        if (telegram)
            ways.Add("Telegram");
        if (google)
            ways.Add("Google");
        if (facebook)
            ways.Add("Facebook");
        ways.Add(email);
        return string.Format(format, string.Join(", ", ways));
    }
}
