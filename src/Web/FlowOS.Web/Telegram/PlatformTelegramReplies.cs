// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Telegram;

/// #4823 — what the platform bot says. Ukrainian, unconditionally, unlike the tenant bot's per-tenant
/// `DefaultLocale`: this bot meets a person who has not chosen a studio yet, so there is no tenant whose
/// locale could be read, and the product's audience is Ukrainian (the same reasoning #4732 used for the
/// address placeholders). A locale of its own is a later question, and a real one — recorded rather than
/// silently answered by hardcoding.
internal static class PlatformTelegramReplies
{
    internal const string AskForContact =
        "Щоб підтвердити номер телефону, натисніть кнопку нижче — Telegram надішле нам номер, на який зареєстровано ваш акаунт.";

    internal const string ShareContactButton = "Поділитися номером";

    internal const string Verified =
        "Номер телефону підтверджено. Можете повертатися до FlowOS.";

    internal const string VerificationFailed =
        "Не вдалося підтвердити номер. Спробуйте ще раз або поверніться до FlowOS і отримайте нове посилання.";

    // Deliberately one message for "unknown", "already used" and "expired": the person's next step is the
    // same in all three, and naming which it was would tell an unknown sender whether a code exists.
    internal const string LinkNotUsable =
        "Це посилання більше не діє. Поверніться до FlowOS і отримайте нове.";

    // #5136 — the sign-in door. Deliberately says nothing about WHO signed in: a bot message is not a
    // place to confirm an identity the person has not yet seen on their own screen, and the browser is
    // about to show it anyway.
    internal const string SignedIn =
        "Готово. Повертайтеся до FlowOS — вас уже впізнано.";

    // #5292 / DEC-122 ruling 5 — the door's code, delivered here instead of by SMS when this chat already
    // exists. The wording mirrors `SendPhoneVerificationCodeHandler.BuildMessage` (the SMS body) rather
    // than inventing a second voice for the same code: a person who has had both should not have to work
    // out that they are the same thing. It names the lifetime for the same reason the SMS does — the code
    // expires, and a message that does not say so invites a retry that spends another one.
    internal static string VerificationCode(string code) =>
        $"FlowOS: {code} — код підтвердження, дійсний {(int)PhoneVerificationCode.Lifetime.TotalMinutes} хв.";

    internal const string StartFirst =
        "Спочатку відкрийте посилання для підтвердження у FlowOS — без нього ми не знаємо, чий це номер.";
}
