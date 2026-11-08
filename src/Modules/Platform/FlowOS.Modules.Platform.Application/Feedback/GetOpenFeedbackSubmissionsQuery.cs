// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

/// <summary>
/// The operator's queue of feedback messages nobody has resolved yet (#5981).
/// </summary>
public sealed record GetOpenFeedbackSubmissionsQuery;

public sealed record FeedbackQueueItem(
    Guid Id,
    string? Name,
    string? Email,
    string Message,
    FeedbackSubmissionStatus Status,
    DateTimeOffset SubmittedAtUtc,
    int? LinkedIssueNumber,
    // #7586 layer 5 — what the board PlatformFeedback shows beside the text: the number, the type, where and on which build, the TraceId that
    // finds it in the logs, and the sender's channel and tick. The sender's contact is the name and masked e-mail above, as before.
    int Number = 0,
    FeedbackKind Kind = FeedbackKind.Unspecified,
    string? Screen = null,
    string? AppVersion = null,
    string? TraceId = null,
    FeedbackReplyChannel ReplyChannel = FeedbackReplyChannel.None,
    bool HasSpace = false,
    bool HandOverAllowed = false,
    bool HandedOver = false,
    bool Replied = false);

public sealed record CountOpenFeedbackSubmissionsQuery;

public sealed class CountOpenFeedbackSubmissionsQueryHandler
{
    private readonly IFeedbackSubmissionRepository _repository;

    public CountOpenFeedbackSubmissionsQueryHandler(IFeedbackSubmissionRepository repository) => _repository = repository;

    // Capped at the queue's own bound, so a count that hits it reads as «N+» exactly as the queue would.
    public Task<int> HandleAsync(CountOpenFeedbackSubmissionsQuery query, CancellationToken cancellationToken)
        => _repository.CountOpenAsync(GetOpenFeedbackSubmissionsQueryHandler.Limit, cancellationToken);
}

public sealed class GetOpenFeedbackSubmissionsQueryHandler
{
    // The form is public but low-volume, so one page is the whole surface — same bound as the lead queue.
    public const int Limit = 200;

    private readonly IFeedbackSubmissionRepository _repository;

    public GetOpenFeedbackSubmissionsQueryHandler(IFeedbackSubmissionRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<FeedbackQueueItem>> HandleAsync(
        GetOpenFeedbackSubmissionsQuery query, CancellationToken cancellationToken)
    {
        var submissions = await _repository.GetOpenAsync(Limit, cancellationToken).ConfigureAwait(false);

        return [.. submissions.Select(s => new FeedbackQueueItem(
            s.Id.Value, s.Name, s.Email?.Value, s.Message, s.Status, s.SubmittedAtUtc, s.LinkedIssueNumber,
            s.Number, s.Kind, s.Screen, s.AppVersion, s.TraceId, s.EffectiveReplyChannel,
            s.ContextSpaceId is not null, s.HandOverAllowed, s.HandedOverAtUtc is not null, s.RepliedAtUtc is not null))];
    }
}
