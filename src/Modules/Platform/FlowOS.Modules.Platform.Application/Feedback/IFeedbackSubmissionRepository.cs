using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

public interface IFeedbackSubmissionRepository
{
    Task AddAsync(FeedbackSubmission submission, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
