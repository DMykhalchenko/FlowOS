// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Web.Account;
using FlowOS.Web.Conversations;
using FlowOS.Web.Localization;
using FlowOS.Web.Support;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Public;

// A report about FlowOS, from the web's form (FeedbackEndpoints) or from the app (#13942): captured, and for an answer in the conversation its text is written into «Підтримка FlowOS».
public sealed class FeedbackIntake(
    SubmitFeedbackHandler submit,
    AttachFeedbackSupportThreadHandler attachThread,
    IConversationsClient conversations,
    IAccountIdentityReader identities,
    IStringLocalizer<SharedResource> localizer,
    ILogger<FeedbackIntake> logger)
{
    /// <summary>The app's report. The name and the confirmed address are read from the account, as the web's page does.</summary>
    public async Task<FeedbackReceipt> TakeFromAppAsync(PlatformActorId person, FeedbackDraft draft, CancellationToken cancellationToken)
    {
        var sender = await identities.ReadAsync(person, cancellationToken).ConfigureAwait(false);
        var traceId = System.Diagnostics.Activity.Current?.TraceId.ToString();
        var number = await TakeAsync(
            new SubmitFeedbackCommand(
                sender?.DisplayName, sender?.ConfirmedEmail, draft.Message.Trim(), Attribution: null, SubmittedBy: null, draft.Kind, draft.Screen, AppVersion, traceId,
                FeedbackReplyChannel.Conversation, draft.Space, draft.HandOver),
            person.Value, cancellationToken).ConfigureAwait(false);
        return new FeedbackReceipt(number, traceId);
    }

    /// <summary>Answers the number of the report. What the aggregate refuses is its <see cref="InvalidOperationException"/>.</summary>
    public async Task<int> TakeAsync(SubmitFeedbackCommand report, Guid? person, CancellationToken cancellationToken)
    {
        var number = await submit.HandleAsync(report, cancellationToken).ConfigureAwait(false);

        // The text they sent is the first message of the thread, so «there you can also clarify» is true from the start. A failure here never loses the report: the submission is
        // already captured and the thread is the copy (the person sees the sent screen either way, and the operator has the report).
        if (report.ReplyChannel is not FeedbackReplyChannel.Conversation || person is not { } sender)
            return number;

        try
        {
            var sent = await conversations
                .SendToSupportAsync(sender, null, ThreadText(localizer, report.Kind, report.Message ?? string.Empty, report.Screen), cancellationToken).ConfigureAwait(false);
            if (sent.Kind != ConversationsResultKind.Success)
                logger.LogWarning("Feedback F-{Number} was captured but its text did not reach the support thread: {Kind} {Message}", number, sent.Kind, sent.Message);
            else
                // The operator's thread reads the report's type, screen and TraceId, and passes it to a space, by this link (#11550, D52-X41).
                await attachThread.HandleAsync(new AttachFeedbackSupportThreadCommand(number, sent.Value), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Feedback F-{Number} was captured but writing it into the support thread failed", number);
        }

        return number;
    }

    // Board ChatSupport: «Помилка · Оплатила заняття о 13:58, … Екран: Оплата заняття» — the type, the person's words, the screen they were on. A thread message holds at most 2000
    // characters (MessageText); a longer report is cut with an ellipsis here — the submission itself keeps every word.
    private const int ThreadTextMax = 1900;

    internal static string ThreadText(IStringLocalizer<SharedResource> localizer, FeedbackKind kind, string message, string? screen)
    {
        var kindWord = kind switch
        {
            FeedbackKind.Complaint => localizer["MeFeedback.KindComplaint"].Value,
            FeedbackKind.Idea => localizer["MeFeedback.KindIdea"].Value,
            _ => localizer["MeFeedback.KindBug"].Value,
        };
        var text = $"{kindWord} · {message}";
        if (!string.IsNullOrWhiteSpace(screen))
            text += $" {string.Format(System.Globalization.CultureInfo.CurrentCulture, localizer["MeFeedback.ThreadScreen"].Value, screen.Trim())}";

        return text.Length <= ThreadTextMax ? text : text[..(ThreadTextMax - 1)].TrimEnd() + "…";
    }

    // The build of the host that took the report, for the app's reports too: a value the sender posts about itself is not evidence of the version.
    internal static readonly string AppVersion = typeof(FeedbackIntake).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
        .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
        .FirstOrDefault()?.InformationalVersion ?? "0.0.0";
}
