// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

/// <summary>
/// #5292 / DEC-122 (channel order reversed by DEC-152) ruling 5 — the chat the platform bot can already speak into for a given number, and
/// the send that spends it. Shared by every door that asks the question.
/// </summary>
/// <remarks>
/// <para>Extracted from <see cref="AccountEndpoints"/> by #5322, when the Telegram branch of the sign-in
/// door became a third caller. The alternative was a third copy of a two-step lookup, and this file
/// exists because of what the review of #5292 already found once: <b>two callers that can disagree about
/// one question is the defect</b>, and the question here has a subtle answer — an unconfigured bot means
/// "no Telegram channel exists here", not "look it up anyway", and the ORDER of a person's bindings
/// decides which Telegram account a sign-in code is delivered to.</para>
/// </remarks>
internal static class PhoneDoorChannel
{
    /// <summary>The chat this number's account can already be messaged in, or null.</summary>
    /// <remarks>
    /// There is no phone → binding query and there is deliberately not one: the number IS the account key
    /// (<c>UserName</c>, DEC-116 (ruling 3 is DEC-117's)), so the composition is the same two steps every other caller makes —
    /// key → actor → that actor's active bindings.
    ///
    /// The bot's own configuration is part of the question, not a separate check the caller might forget.
    /// <c>PlatformTelegramBotSender.SendAsync</c> returns silently when the bot is unconfigured, so
    /// choosing Telegram on a stand with no token would leave a door saying a code was sent while nothing
    /// was — the exact shape of the outage DEC-122 came from (#5284), and invisible in the same way.
    /// </remarks>
    internal static async Task<long?> ResolveActiveTelegramChatIdAsync(
        AccountPhoneKey phoneKey,
        UserManager<FlowOSUser> userManager,
        IPlatformTelegramBindingRepository telegramBindings,
        bool botConfigured,
        CancellationToken cancellationToken)
    {
        if (!botConfigured)
            return null;

        var user = await userManager.FindByNameAsync(phoneKey.Value);
        if (user is null)
            return null;

        var bindings = await telegramBindings.ListActiveByActorAsync(PlatformActorId.From(user.Id), cancellationToken);

        // Newest activation, which the repository orders rather than each caller — activating a binding
        // revokes every older one (`PlatformTelegramVerificationHandler`), so in a healthy database this
        // list holds at most one row and the order is moot. It matters exactly where it is hardest to
        // notice: a row that predates that supersede loop, or a partial write, leaves two active
        // bindings, and an unordered `First` would then deliver a sign-in code to whichever Telegram
        // account the database happened to return — including one the person superseded.
        return bindings
            .Where(b => b.TelegramChatId is not null)
            .Select(b => b.TelegramChatId)
            .FirstOrDefault();
    }

    /// <summary>Issues a verification code and puts it in that chat. Returns the code and whether the
    /// send landed, so a caller with a fallback can text THIS code rather than minting a second one
    /// (#5299 — two rows for one phone, only one delivered, and <c>FindLatestAsync</c> free to pick the
    /// undelivered one).</summary>
    internal static async Task<(PhoneVerificationCode Code, bool Delivered)> SendVerificationCodeViaTelegramAsync(
        long chatId,
        AccountPhoneKey phone,
        PhoneOtpPurpose purpose,
        SendPhoneVerificationCodeHandler sendHandler,
        IPlatformTelegramBotSender telegramSender,
        Func<string, string> composeMessage,
        CancellationToken cancellationToken)
    {
        var otp = await sendHandler.IssueAsync(phone, purpose, cancellationToken);

        return (otp, await telegramSender.SendAsync(chatId, composeMessage(otp.Code), cancellationToken));
    }
}
