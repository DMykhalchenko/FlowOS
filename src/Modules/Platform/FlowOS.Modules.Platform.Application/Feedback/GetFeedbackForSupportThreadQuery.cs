// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

public sealed record GetFeedbackForSupportThreadQuery(Guid ThreadId);

/// <summary>The newest report written into a support thread, as the operator's thread shows it (board PlatformInboxPerson): its type, screen and build, the TraceId, and the hand-over to a space.</summary>
public sealed record FeedbackForThread(
    Guid SubmissionId,
    int Number,
    FeedbackKind Kind,
    string? Screen,
    string? AppVersion,
    string? TraceId,
    bool HasSpace,
    bool HandOverAllowed,
    bool HandedOver);

public sealed class GetFeedbackForSupportThreadHandler
{
    private readonly IFeedbackSubmissionRepository _repository;

    public GetFeedbackForSupportThreadHandler(IFeedbackSubmissionRepository repository) => _repository = repository;

    /// <summary>Null when no report went into the thread. The sender's name, address and the text are NOT here: the thread holds the text and the operator never sees a contact (D37-G3).</summary>
    public async Task<FeedbackForThread?> HandleAsync(GetFeedbackForSupportThreadQuery query, CancellationToken cancellationToken)
    {
        var s = await _repository.FindLatestBySupportThreadAsync(query.ThreadId, cancellationToken).ConfigureAwait(false);
        return s is null
            ? null
            : new FeedbackForThread(s.Id.Value, s.Number, s.Kind, s.Screen, s.AppVersion, s.TraceId, s.ContextSpaceId is not null, s.HandOverAllowed, s.HandedOverAtUtc is not null);
    }
}
