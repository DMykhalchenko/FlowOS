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

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
