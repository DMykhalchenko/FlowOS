// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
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

    // #6977 released leg. LinkedIssueNumber is a plain int? column — `IN` translates cleanly; SubmittedBy is a
    // value-converted nullable Guid, so `!= null` becomes `submitted_by IS NOT NULL`. Ids only: the released
    // handler re-resolves the reach-back actor per submission (DEC-160), so a row cleared between this read and
    // the drain self-suppresses rather than sending to nobody.
    public async Task<IReadOnlyList<FeedbackSubmissionId>> GetOptedInByLinkedIssueNumbersAsync(
        IReadOnlyCollection<int> issueNumbers, CancellationToken cancellationToken)
    {
        if (issueNumbers.Count == 0)
            return [];

        var numbers = issueNumbers as int[] ?? issueNumbers.ToArray();
        return await _db.FeedbackSubmissions
            .Where(f => f.LinkedIssueNumber != null
                && numbers.Contains(f.LinkedIssueNumber.Value)
                && f.SubmittedBy != null)
            .Select(f => f.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // Oldest first — a visitor waiting for someone to read their message is who this queue is worked for.
    public Task<FeedbackSubmission?> FindByNumberAsync(int number, CancellationToken cancellationToken)
        => _db.FeedbackSubmissions.FirstOrDefaultAsync(f => f.Number == number, cancellationToken);

    public Task<FeedbackSubmission?> FindLatestBySupportThreadAsync(Guid threadId, CancellationToken cancellationToken)
        => _db.FeedbackSubmissions
            .Where(f => f.SupportThreadId == threadId)
            .OrderByDescending(f => f.Number)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<FeedbackSubmission>> GetOpenAsync(int limit, CancellationToken cancellationToken)
        => await _db.FeedbackSubmissions
            .Where(f => f.Status != FeedbackSubmissionStatus.Resolved && f.ReplyChannel != FeedbackReplyChannel.Conversation)
            .OrderBy(f => f.SubmittedAtUtc).ThenBy(f => f.Id) // #11449 — the cut at `limit` must not move between two messages of one instant
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<int> CountOpenAsync(int limit, CancellationToken cancellationToken)
        => _db.FeedbackSubmissions
            .Where(f => f.Status != FeedbackSubmissionStatus.Resolved && f.ReplyChannel != FeedbackReplyChannel.Conversation)
            .OrderBy(f => f.SubmittedAtUtc)
            .Take(limit)
            .CountAsync(cancellationToken);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException ex) when (!ex.IsDatabaseAbort())
        {
            // The xmin token didn't match: another operator changed this message between our read and our
            // write. It is the same refusal as acting on a state that no longer allows the move. A deadlock
            // or serialization failure is not that — nobody changed the message — so it is not caught here.
            throw new InvalidOperationException("feedback.invalid_transition");
        }
    }
}
