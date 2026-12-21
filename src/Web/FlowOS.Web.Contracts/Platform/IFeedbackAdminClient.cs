// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>
/// The operator's end of the feedback queue (#5981).
/// </summary>
public interface IFeedbackAdminClient
{
    Task<IReadOnlyList<FeedbackQueueItem>> GetOpenAsync(CancellationToken cancellationToken);

    Task<FeedbackResult> StartAsync(Guid submissionId, OperatorContext @operator, string reason, CancellationToken cancellationToken);

    Task<FeedbackResult> ResolveAsync(Guid submissionId, OperatorContext @operator, string reason, CancellationToken cancellationToken);

    Task<FeedbackResult> LinkIssueAsync(
        Guid submissionId, int? issueNumber, OperatorContext @operator, string reason, CancellationToken cancellationToken);

    // #7586 layer 4 — passes the message on to the space it is about; allowed only by the sender's tick.
    Task<FeedbackResult> HandOverAsync(Guid submissionId, OperatorContext @operator, string reason, CancellationToken cancellationToken);

    // #7586 layer 3 — answers the sender through the channel they chose; the error code says why nothing was sent.
    Task<FeedbackResult> ReplyAsync(
        Guid submissionId, string? text, OperatorContext @operator, string reason, CancellationToken cancellationToken);
}

public sealed record FeedbackResult(bool Success, string? ErrorCode)
{
    public static FeedbackResult Ok() => new(true, null);
    public static FeedbackResult Fail(string errorCode) => new(false, errorCode);
}
