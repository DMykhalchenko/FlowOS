// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Modules.Platform.Infrastructure.Persistence;

namespace FlowOS.Modules.Platform.Infrastructure.Feedback;

public sealed class FeedbackSubmissionRepository : IFeedbackSubmissionRepository
{
    private readonly PlatformDbContext _db;
    public FeedbackSubmissionRepository(PlatformDbContext db) => _db = db;

    public Task AddAsync(FeedbackSubmission submission, CancellationToken cancellationToken)
    {
        _db.FeedbackSubmissions.Add(submission);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
