// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

public interface IFeedbackSubmissionRepository
{
    Task AddAsync(FeedbackSubmission submission, CancellationToken cancellationToken);

    // #5981 — the operator queue lookup, by primary key.
    Task<FeedbackSubmission?> FindByIdAsync(FeedbackSubmissionId id, CancellationToken cancellationToken);

    // #5981 — messages not yet Resolved (New and InProgress), oldest first: the queue an operator works down.
    Task<IReadOnlyList<FeedbackSubmission>> GetOpenAsync(int limit, CancellationToken cancellationToken);

    // #5981 — how many messages are open, capped at `limit`, for the platform home. A count, not the rows: the
    // home renders on every visit and only needs the number.
    Task<int> CountOpenAsync(int limit, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
