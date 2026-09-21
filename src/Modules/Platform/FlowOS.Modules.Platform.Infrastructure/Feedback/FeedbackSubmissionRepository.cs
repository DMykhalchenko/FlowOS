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

    public Task<int> CountOpenAsync(int limit, CancellationToken cancellationToken)
        => _db.FeedbackSubmissions
            .Where(f => f.Status != FeedbackSubmissionStatus.Resolved)
            .OrderBy(f => f.SubmittedAtUtc)
            .Take(limit)
            .CountAsync(cancellationToken);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The xmin token didn't match: another operator changed this message between our read and our
            // write. It is the same refusal as acting on a state that no longer allows the move.
            throw new InvalidOperationException("feedback.invalid_transition");
        }
    }
}
