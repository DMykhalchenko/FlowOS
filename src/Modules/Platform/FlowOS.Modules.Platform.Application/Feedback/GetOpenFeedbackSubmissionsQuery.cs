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
    int? LinkedIssueNumber);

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
            s.Id.Value, s.Name, s.Email?.Value, s.Message, s.Status, s.SubmittedAtUtc, s.LinkedIssueNumber))];
    }
}
