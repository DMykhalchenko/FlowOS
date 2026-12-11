// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Infrastructure;

// #12704 — the notices of a subscription's life, which `SubscriptionSubjectNotificationHandler` requests on Telegram as well as by e-mail and in the app.
// Without a text here the dispatcher marks the request Failed and retries it. The keys are the notification keys under the resolver's one `telegram.` prefix
// step (the e-mail texts are the source; a notice has no placeholder, the date or the result is read in FlowOS).
internal static class TelegramSubscriptionNotices
{
    internal static IReadOnlyDictionary<string, Dictionary<string, string>> All { get; } = new Dictionary<string, Dictionary<string, string>>
    {
        ["telegram.platform.subscription.charge_failed"] = Text(
            "A recurring charge for your FlowOS subscription failed. Open FlowOS to see what happens next.",
            "Не вдалося списати черговий платіж за вашу підписку FlowOS. Що далі — дивіться у FlowOS."),
        ["telegram.platform.subscription.suspended"] = Text(
            "Your FlowOS Pro subscription has been suspended after a failed charge. Your data is kept — reactivate it any time in FlowOS.",
            "Вашу підписку FlowOS Pro призупинено через невдале списання. Ваші дані збережено — відновити підписку можна будь-коли у FlowOS."),
        ["telegram.platform.subscription.trial_expired"] = Text(
            "Your FlowOS Pro trial ended with no payment method on file. Your data is kept — start again any time in FlowOS.",
            "Ваш пробний період FlowOS Pro завершився без прив’язаного способу оплати. Ваші дані збережено — почати знову можна будь-коли у FlowOS."),
        ["telegram.platform.subscription.card_missing"] = Text(
            "There is no card for Pro. Extend Pro in FlowOS so that it does not stop.",
            "Картки для Pro немає. Продовжіть Pro у FlowOS, щоб він не зупинився."),
        ["telegram.platform.subscription.ended_without_card"] = Text(
            "Your paid FlowOS Pro period has ended and there was no card for the next charge. Your data is kept. You can get Pro back any time in FlowOS.",
            "Оплачений період FlowOS Pro завершився, а картки для наступного списання немає. Ваші дані збережено. Повернути Pro можна будь-коли у FlowOS."),
        ["telegram.platform.subscription.discount_expired"] = Text(
            "The discount on your FlowOS subscription has ended. Future charges will be at the full price. Details are in FlowOS.",
            "Термін дії знижки на вашу підписку FlowOS закінчився. Наступні списання будуть за повною ціною. Деталі — у FlowOS."),
        ["telegram.platform.subscription.trial_extended"] = Text(
            "Your FlowOS trial period has been extended. The new end date is in FlowOS.",
            "Ваш пробний період FlowOS продовжено. Нову дату закінчення дивіться у FlowOS."),
        ["telegram.platform.subscription.grace_granted"] = Text(
            "You were given a grace period for your FlowOS payment. The date is in FlowOS.",
            "Вам надано відстрочку оплати FlowOS. Дату дивіться у FlowOS."),
        ["telegram.platform.subscription.charge_retry_requested"] = Text(
            "We tried to charge your card again for your FlowOS subscription. The result is in FlowOS.",
            "Ми повторно спробували списати кошти за вашою підпискою FlowOS. Результат дивіться у FlowOS."),
        ["telegram.platform.subscription.dunning_stopped"] = Text(
            "We paused automatic payment retries for your FlowOS subscription. Your access is not affected.",
            "Ми призупинили автоматичні спроби списання за вашою підпискою FlowOS. Це не впливає на ваш доступ."),
        ["telegram.platform.subscription.dunning_restarted"] = Text(
            "We resumed automatic payment retries for your FlowOS subscription.",
            "Ми відновили автоматичні спроби списання за вашою підпискою FlowOS."),
        ["telegram.platform.subscription.cancellation_scheduled"] = Text(
            "Your FlowOS subscription is scheduled to be cancelled at the end of the current paid period. The exact date is in FlowOS.",
            "Вашу підписку FlowOS буде скасовано в кінці поточного оплаченого періоду. Точну дату дивіться у FlowOS."),
        ["telegram.platform.subscription.invoice_settlement_confirmed"] = Text(
            "We confirmed receipt of your FlowOS subscription payment. Your subscription is now active.",
            "Ми підтвердили надходження оплати за вашою підпискою FlowOS. Підписку активовано."),
        ["telegram.platform.subscription.suspension_lifted"] = Text(
            "The suspension of your FlowOS subscription has been lifted. Open FlowOS to see where it stands now.",
            "Призупинення вашої підписки FlowOS знято. Відкрийте FlowOS, щоб побачити її стан."),
    };

    private static Dictionary<string, string> Text(string en, string uk) => new()
    {
        ["en"] = en,
        ["uk"] = uk,
        ["uk-UA"] = uk,
    };
}
