// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>Where a support thread stands for the operator (D52-X41): read off the thread, never stored — except «closed», which an operator sets.</summary>
public enum SupportThreadState
{
    /// <summary>The operator has not written into the thread yet.</summary>
    New = 0,

    /// <summary>The newest message is the counterpart's, after an operator wrote.</summary>
    Waiting = 1,

    /// <summary>The newest message is the operator's.</summary>
    Answered = 2,

    /// <summary>An operator closed it and the counterpart has not written since.</summary>
    Closed = 3,
}

/// <summary>The filter chips of the queue: «Нові · Чекають відповіді · Люди · Простори · Закриті» and the whole of it.</summary>
public enum SupportInboxFilter
{
    Open = 0,
    New = 1,
    Waiting = 2,
    People = 3,
    Spaces = 4,
    Closed = 5,
}

public sealed record SupportInboxRow(
    ConversationId Id,
    ConversationPartyKind CounterpartKind,
    Guid CounterpartId,
    SupportThreadState State,
    string LastText,
    DateTimeOffset LastAt,
    bool LastFromPlatform,
    int? TaskNumber,
    bool LastIsReport = false,
    string? ReportedText = null);

/// <summary>The rows of the chosen chip, newest first, and the counters of the two chips that carry one.</summary>
public sealed record SupportInboxResult(IReadOnlyList<SupportInboxRow> Rows, int NewCount, int WaitingCount);

public sealed record SupportInboxQuery(SupportInboxFilter Filter = SupportInboxFilter.Open);

/// <summary>
/// The operator's queue of support threads (DEC-425, D52-X41): one row per thread of a person or a space with the platform. It is deliberately NOT scoped to a
/// participant — the operator reads every thread — so the caller is the only door: a Platform handler that has checked the role (<see cref="PartyAccess"/> refuses
/// the platform as a party any person's door may act as). The newest <see cref="Window"/> threads are read and the chip is applied to them.
/// </summary>
public sealed class SupportInboxHandler
{
    public const int Window = 300;
    public const int PreviewLength = 140;

    private readonly IConversationRepository _conversations;

    public SupportInboxHandler(IConversationRepository conversations) => _conversations = conversations;

    public async Task<SupportInboxResult> HandleAsync(SupportInboxQuery query, CancellationToken cancellationToken)
    {
        var threads = await _conversations.ListSupportAsync(Window, cancellationToken).ConfigureAwait(false);
        var ids = threads.Select(t => t.Id).ToList();
        // D52-X60: the queue reads the exchange — the founder's welcome is neither a request nor the platform's answer.
        var last = await _conversations.GetLastExchangedMessagesAsync(ids, cancellationToken).ConfigureAwait(false);
        var answered = await _conversations.GetPlatformWrittenAsync(ids, cancellationToken).ConfigureAwait(false);

        var reports = await _conversations.GetNewestReportsAsync(ids, cancellationToken).ConfigureAwait(false);

        var rows = new List<SupportInboxRow>(threads.Count);
        foreach (var thread in threads)
        {
            // A thread opened with no message (a person who opened the screen and sent nothing) is not a request for anything.
            if (!last.TryGetValue(thread.Id, out var message))
                continue;

            var counterpart = thread.PartyA.IsPlatform ? thread.PartyB : thread.PartyA;
            var fromPlatform = message.OnBehalfOf.IsPlatform;
            // The last word of the thread is a complaint: the row shows the message complained about (board PlatformInboxReport), and only that one is read.
            var report = reports.TryGetValue(thread.Id, out var newest) && newest.SupportMessageId == message.Id ? newest : null;
            var reported = report?.MessageId is { } reportedId
                ? await _conversations.FindMessageAsync(report.ConversationId, reportedId, cancellationToken).ConfigureAwait(false)
                : null;
            rows.Add(new SupportInboxRow(
                thread.Id,
                counterpart.Kind,
                counterpart.Id,
                StateOf(thread, fromPlatform, answered.Contains(thread.Id)),
                Preview(message),
                message.SentAt,
                fromPlatform,
                thread.SupportTaskNumber,
                report is not null,
                reported is { IsRedacted: false } ? Preview(reported) : null));
        }

        var open = rows.Where(r => r.State != SupportThreadState.Closed).ToList();
        var filtered = query.Filter switch
        {
            SupportInboxFilter.New => open.Where(r => r.State == SupportThreadState.New),
            SupportInboxFilter.Waiting => open.Where(r => r.State == SupportThreadState.Waiting),
            SupportInboxFilter.People => open.Where(r => r.CounterpartKind == ConversationPartyKind.Person),
            SupportInboxFilter.Spaces => open.Where(r => r.CounterpartKind == ConversationPartyKind.Space),
            SupportInboxFilter.Closed => rows.Where(r => r.State == SupportThreadState.Closed),
            _ => open,
        };

        return new SupportInboxResult(
            [.. filtered.OrderByDescending(r => r.LastAt).ThenByDescending(r => r.Id.Value)],
            open.Count(r => r.State == SupportThreadState.New),
            open.Count(r => r.State == SupportThreadState.Waiting));
    }

    /// <summary>The state of one thread, in one place: closed first, then «the operator has not written», then who wrote last.</summary>
    public static SupportThreadState StateOf(Conversation thread, bool lastFromPlatform, bool platformHasWritten) =>
        thread.SupportClosedAt is not null ? SupportThreadState.Closed
        : !platformHasWritten ? SupportThreadState.New
        : lastFromPlatform ? SupportThreadState.Answered
        : SupportThreadState.Waiting;

    private static string Preview(Message message)
    {
        var text = message.IsRedacted ? string.Empty : message.Text;
        var elements = System.Globalization.StringInfo.GetTextElementEnumerator(text);
        var cut = 0;
        var count = 0;
        while (count < PreviewLength && elements.MoveNext())
        {
            cut = elements.ElementIndex + elements.GetTextElement().Length;
            count++;
        }

        return cut == text.Length ? text : text[..cut];
    }
}
