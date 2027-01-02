// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Application.PlatformAdmin;

namespace FlowOS.Web.Platform;

/// <summary>Who a support thread is with, as the operator reads it: a space by its name, a person by a short name — never a surname, a contact or an id (D52-X41).</summary>
public sealed record SupportCounterpart(ConversationPartyKind Kind, Guid Id, string Name);

public sealed record SupportInboxItem(
    Guid Id, SupportCounterpart Who, SupportThreadState State, string LastText, DateTimeOffset LastAt, bool LastFromPlatform, int? TaskNumber, bool LastIsReport = false, string? ReportedText = null);

/// <summary>The rows of the chosen chip, the counters of the chips that carry one, and how many old feedbacks of the earlier queue are still open (the quiet last row).</summary>
public sealed record SupportInbox(IReadOnlyList<SupportInboxItem> Items, int NewCount, int WaitingCount, int LegacyOpenCount);

/// <summary><paramref name="Author"/> is the first name of the operator for a message of the platform and the counterpart's short name for the other side.</summary>
public sealed record SupportThreadLine(DateTimeOffset At, bool FromPlatform, string? Author, string Text);

/// <summary>The newest report written into the thread (board PlatformInboxPerson): its type, the screen and build, the TraceId, and where it stands on the hand-over to a space. Never the sender's contact.</summary>
public sealed record SupportThreadFeedback(
    FlowOS.Modules.Platform.Domain.Feedback.FeedbackKind Kind, string? Screen, string? AppVersion, string? TraceId, bool HasSpace, bool HandOverAllowed, bool HandedOver);

/// <summary>
/// The newest complaint of the thread (#14135, board PlatformInboxReport). <paramref name="About"/> carries the whole name: the operator has to know whom it is about.
/// <paramref name="Text"/> is the one message complained about; null when the complaint names none or the message has been erased.
/// </summary>
public sealed record SupportThreadComplaint(MessageReportReason Reason, SupportCounterpart About, bool NamesMessage, string? Text, DateTimeOffset At);

public sealed record SupportThreadDetail(
    Guid Id, SupportCounterpart Who, SupportThreadState State, int? TaskNumber, IReadOnlyList<SupportThreadLine> Lines, SupportThreadFeedback? Feedback = null, SupportThreadComplaint? Complaint = null);

/// <summary>The operator's end of the support threads (D52-X41, DEC-425): the queue, one thread, and the three audited acts — each with a reason.</summary>
public interface ISupportInboxAdminClient
{
    Task<SupportInbox> GetInboxAsync(SupportInboxFilter filter, CancellationToken cancellationToken);

    Task<SupportThreadDetail?> GetThreadAsync(Guid conversationId, CancellationToken cancellationToken);

    /// <summary>The first name the operator is shown by in «Підтримка FlowOS» (DEC-425), or null when their profile has none.</summary>
    Task<string?> GetOperatorFirstNameAsync(PlatformActorId @operator, CancellationToken cancellationToken);

    Task<FeedbackResult> ReplyAsync(Guid conversationId, string? text, OperatorContext @operator, string reason, CancellationToken cancellationToken);

    Task<FeedbackResult> CloseAsync(Guid conversationId, OperatorContext @operator, string reason, CancellationToken cancellationToken);

    Task<FeedbackResult> LinkTaskAsync(Guid conversationId, int? number, OperatorContext @operator, string reason, CancellationToken cancellationToken);

    /// <summary>Passes the newest report of the thread on to the space it is about — only by the sender's tick, once, audited against the space (the existing feedback hand-over).</summary>
    Task<FeedbackResult> HandOverAsync(Guid conversationId, OperatorContext @operator, string reason, CancellationToken cancellationToken);
}
