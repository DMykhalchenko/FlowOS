using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeFeedbackSubmissionRepository : IFeedbackSubmissionRepository
{
    private readonly List<FeedbackSubmission> _stored = [];

    public IReadOnlyList<FeedbackSubmission> Stored => _stored;
    public int SaveCount { get; private set; }

    public Task AddAsync(FeedbackSubmission submission, CancellationToken cancellationToken)
    {
        _stored.Add(submission);
        return Task.CompletedTask;
    }

    public Task<FeedbackSubmission?> FindByIdAsync(FeedbackSubmissionId id, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(s => s.Id == id));

    public Task<FeedbackSubmission?> FindByNumberAsync(int number, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(s => s.Number == number));

    public Task<FeedbackSubmission?> FindLatestBySupportThreadAsync(Guid threadId, CancellationToken cancellationToken)
        => Task.FromResult(_stored.Where(s => s.SupportThreadId == threadId).OrderByDescending(s => s.Number).FirstOrDefault());

    public Task<IReadOnlyList<FeedbackSubmissionId>> GetOptedInByLinkedIssueNumbersAsync(
        IReadOnlyCollection<int> issueNumbers, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<FeedbackSubmissionId>>([.. _stored
            .Where(s => s.LinkedIssueNumber is not null
                && issueNumbers.Contains(s.LinkedIssueNumber.Value)
                && s.SubmittedBy is not null)
            .Select(s => s.Id)]);

    public Task<IReadOnlyList<FeedbackSubmission>> GetOpenAsync(int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<FeedbackSubmission>>([.. _stored
            .Where(s => s.Status != FeedbackSubmissionStatus.Resolved)
            .OrderBy(s => s.SubmittedAtUtc)
            .Take(limit)]);

    public Task<int> CountOpenAsync(int limit, CancellationToken cancellationToken)
        => Task.FromResult(Math.Min(limit, _stored.Count(s => s.Status != FeedbackSubmissionStatus.Resolved)));

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
