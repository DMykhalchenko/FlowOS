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

    // #5290 / #5292 — the two codes this bot delivers when a chat already exists, in place of an SMS.
    // Both mirror `SendPhoneVerificationCodeHandler.BuildMessage` (the SMS body) rather than inventing a
    // second voice for the same digits, and both name the lifetime for the reason the SMS does: a code
    // that expires without saying so invites a retry that costs another send.
    //
    // They are kept apart because the two doors are doing different things to the person — the sign-in
    // door confirms a number that may not have an account yet, recovery gets someone back INTO one — and
    // a single wording would be wrong on one of them. Neither says anything the recipient did not
    // already know: the message goes to a chat only that person's own account holds.
    internal static string VerificationCode(string code) =>
        $"FlowOS: {code} — код підтвердження, дійсний {(int)PhoneVerificationCode.Lifetime.TotalMinutes} хв.";

    internal static string RecoveryCode(string code) =>
        $"FlowOS: {code} — код відновлення доступу, дійсний {(int)PhoneVerificationCode.Lifetime.TotalMinutes} хв.";

    // #5326 — the sign-in door's second step, and THE most load-bearing string in this file. The number
    // itself is only two digits; what actually stops a link forwarded to a stranger is the second
    // sentence, which tells someone who was not expecting this that the right move is to type nothing.
    // An attacker holds the number too (it is on their own screen) and can dictate it — so if this text
    // is ever trimmed as verbose, the mechanism it belongs to goes with it. See
    // TelegramSignInCode.ConfirmationNumber.
    internal const string AskForConfirmationNumber =
        "Надішліть у відповідь дві цифри, показані на екрані входу у FlowOS.\n\n"
        + "Якщо ви зараз не входили до FlowOS — не надсилайте нічого. Хтось інший намагається увійти, "
        + "і ці цифри показані на ЙОГО екрані: надіславши їх, ви впустите його у свій акаунт.";

    internal const string WrongConfirmationNumber =
        "Цифри не збігаються. Перевірте екран входу у FlowOS і надішліть їх ще раз.";

    // Deliberately the same answer for "no sign-in is waiting on this chat" and "the one that was has
    // expired": both mean the person starts again from the browser, and the row this bot could name is
    // one it must not confirm the existence of.
    internal const string NothingToConfirm =
        "Зараз немає входу, який чекає на підтвердження. Поверніться до FlowOS і почніть спочатку.";

    // #5520 — one number, two accounts. The bot cannot choose between them and must not: picking
    // would bind Telegram to whichever account happened to be keyed by the number, and Telegram is
    // exactly the authenticator the person would then be told to use.
    internal const string SplitAcrossAccounts =
        "Цей номер зараз належить двом акаунтам, тож ми не можемо самі обрати, у який вас "
        + "впустити — це вирішує людина, а не бот. Напишіть нам, ми об’єднаємо їх і збережемо все ваше.";

    // #5876 / flowos-ops#1984 — the SplitAcrossAccounts hazard, one identifier over: this Telegram
    // account, not a phone number. Same refusal, same tail ("a human decides, write to us and we merge
    // and keep everything") — only the opening clause differs, since SplitAcrossAccounts's wording names
    // a number this update never had. Mirrors SplitAcrossAccounts's structure, not just its meaning: it
    // names BOTH accounts up front ("з яким із двох"), so nothing later needs a plural pronoun with
    // nothing plural stated to point back to.
    // DEC-432 item 9 (owner 04.12) — one Telegram is the sign-in of one account.
    internal const string TelegramIsAnotherAccountsKey =
        "Цей Telegram уже є входом до іншого облікового запису. Увійдіть через нього й додайте інші способи там.";

    internal const string TelegramAccountAlreadyBound =
        "Цей Telegram-акаунт уже використовується для підтвердження іншого акаунта FlowOS, "
        + "тож ми не можемо самі вирішити, з яким із двох йому лишитися — це вирішує людина, а не бот. "
        + "Напишіть нам, і ми об’єднаємо акаунти та збережемо все ваше.";

    internal const string StartFirst =
        "Спочатку відкрийте посилання для підтвердження у FlowOS — без нього ми не знаємо, чий це номер.";
}
