// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

public interface IFeedbackSubmissionRepository
{
    Task AddAsync(FeedbackSubmission submission, CancellationToken cancellationToken);

    // #5981 — the operator queue lookup, by primary key.
    Task<FeedbackSubmission?> FindByIdAsync(FeedbackSubmissionId id, CancellationToken cancellationToken);

    // #6977 released leg — the opted-in submissions (SubmittedBy set) whose LinkedIssueNumber is one of the
    // just-released window's FlowOS issue numbers, so each submitter can be told their change shipped and have
    // SubmittedBy cleared. Ids only — the handler re-resolves the actor per submission (DEC-160).
    Task<IReadOnlyList<FeedbackSubmissionId>> GetOptedInByLinkedIssueNumbersAsync(
        IReadOnlyCollection<int> issueNumbers, CancellationToken cancellationToken);

    // #5981 — messages not yet Resolved (New and InProgress), oldest first: the queue an operator works down. A report whose answer is promised in the support thread
    // (reply channel Conversation, #11550) is not here: it is a thread of the «Звернення» queue.
    Task<IReadOnlyList<FeedbackSubmission>> GetOpenAsync(int limit, CancellationToken cancellationToken);

    // #5981 — how many messages are open, capped at `limit`, for the platform home. A count, not the rows: the
    // home renders on every visit and only needs the number.
    Task<int> CountOpenAsync(int limit, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
