// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

public sealed record SupportThreadQuery(ConversationId ConversationId, int Take = 100);

/// <summary>
/// The newest complaint written into the thread (#14135, board PlatformInboxReport): who it is about, why, and the ONE message it names. <paramref name="Text"/> is null when the
/// complaint names no message or the message has been erased. The conversation it came from is never opened here.
/// </summary>
public sealed record SupportThreadReport(
    MessageReportReason Reason, ConversationPartyKind ReportedKind, Guid ReportedId, bool NamesMessage, string? Text, DateTimeOffset At);

/// <summary>The thread the operator has open: who it is with, where it stands, the issue made from it, and its messages oldest first.</summary>
public sealed record SupportThreadView(
    ConversationId Id,
    ConversationPartyKind CounterpartKind,
    Guid CounterpartId,
    SupportThreadState State,
    int? TaskNumber,
    IReadOnlyList<MessageView> Messages,
    SupportThreadReport? Report = null);

/// <summary>
/// One support thread for the operator (D52-X41). Like <see cref="SupportInboxHandler"/> it is read by the thread's id and NOT by a participant, so the caller — a
/// Platform handler that has checked the role — is the only door. A conversation that is not a support one is «not found»: this door opens nothing else.
/// </summary>
public sealed class SupportThreadHandler
{
    private readonly IConversationRepository _conversations;

    public SupportThreadHandler(IConversationRepository conversations) => _conversations = conversations;

    public async Task<SupportThreadView> HandleAsync(SupportThreadQuery query, CancellationToken cancellationToken)
    {
        var thread = await _conversations.FindSupportAsync(query.ConversationId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Conversations.NotAParticipant);

        var newestFirst = await _conversations
            .GetMessagesAsync(thread.Id, null, Math.Clamp(query.Take, 1, 200), cancellationToken)
            .ConfigureAwait(false);
        var messages = newestFirst
            .OrderBy(m => m.SentAt).ThenBy(m => m.Id.Value)
            .Select(m => new MessageView(m.Id, m.Author, m.OnBehalfOf, m.Text, m.SentAt, m.IsRedacted, m.Context, m.Kind))
            .ToList();
        // D52-X60: the operator sees the welcome — it is what the person answers — but the state is read off the exchange, as the queue reads it.
        var exchanged = messages.Where(m => m.Kind == MessageKind.Regular).ToList();

        var counterpart = thread.PartyA.IsPlatform ? thread.PartyB : thread.PartyA;
        var lastFromPlatform = exchanged.Count > 0 && exchanged[^1].OnBehalfOf.IsPlatform;
        var platformWrote = exchanged.Any(m => m.OnBehalfOf.IsPlatform);
        return new SupportThreadView(
            thread.Id,
            counterpart.Kind,
            counterpart.Id,
            SupportInboxHandler.StateOf(thread, lastFromPlatform, platformWrote),
            thread.SupportTaskNumber,
            messages,
            await ReportOfAsync(thread.Id, cancellationToken).ConfigureAwait(false));
    }

    private async Task<SupportThreadReport?> ReportOfAsync(ConversationId thread, CancellationToken cancellationToken)
    {
        if (!(await _conversations.GetNewestReportsAsync([thread], cancellationToken).ConfigureAwait(false)).TryGetValue(thread, out var report))
            return null;

        var message = report.MessageId is { } id
            ? await _conversations.FindMessageAsync(report.ConversationId, id, cancellationToken).ConfigureAwait(false)
            : null;
        return new SupportThreadReport(
            report.Reason, report.Reported.Kind, report.Reported.Id, report.MessageId is not null,
            message is { IsRedacted: false } ? message.Text : null, message?.SentAt ?? report.CreatedAt);
    }
}
