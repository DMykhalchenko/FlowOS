// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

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

    public Task<FeedbackSubmission?> FindByIdAsync(FeedbackSubmissionId id, CancellationToken cancellationToken)
        => _db.FeedbackSubmissions.FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

    // Oldest first — a visitor waiting for someone to read their message is who this queue is worked for.
    public async Task<IReadOnlyList<FeedbackSubmission>> GetOpenAsync(int limit, CancellationToken cancellationToken)
        => await _db.FeedbackSubmissions
            .Where(f => f.Status != FeedbackSubmissionStatus.Resolved)
            .OrderBy(f => f.SubmittedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
