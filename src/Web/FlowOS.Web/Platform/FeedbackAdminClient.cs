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

// Each operation resolves its handler from a fresh DI child scope rather than constructor-injecting it,
// so an overlapping read never shares (and races on) the one circuit-scoped DbContext (#2453, ADR-0014).
public sealed class FeedbackAdminClient : IFeedbackAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public FeedbackAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<FeedbackQueueItem>> GetOpenAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetOpenFeedbackSubmissionsQueryHandler>();
        return await handler
            .HandleAsync(new GetOpenFeedbackSubmissionsQuery(), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<FeedbackResult> StartAsync(Guid submissionId, OperatorContext @operator, string reason, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<StartFeedbackSubmissionHandler>();
        try
        {
            await handler
                .HandleAsync(new StartFeedbackSubmissionCommand(new FeedbackSubmissionId(submissionId), @operator, reason), cancellationToken)
                .ConfigureAwait(false);
            return FeedbackResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            // The aggregate's dot-namespaced keys (feedback.invalid_transition, feedback.not_found) reach the
            // page as codes it localizes — never as a raw exception message.
            return FeedbackResult.Fail(ex.Message);
        }
    }

    public async Task<FeedbackResult> ResolveAsync(
        Guid submissionId, OperatorContext @operator, string reason, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ResolveFeedbackSubmissionHandler>();
        try
        {
            await handler
                .HandleAsync(
                    new ResolveFeedbackSubmissionCommand(new FeedbackSubmissionId(submissionId), @operator, reason),
                    cancellationToken)
                .ConfigureAwait(false);
            return FeedbackResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return FeedbackResult.Fail(ex.Message);
        }
    }

    public async Task<FeedbackResult> HandOverAsync(Guid submissionId, OperatorContext @operator, string reason, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<HandOverFeedbackSubmissionHandler>();
        try
        {
            await handler
                .HandleAsync(new HandOverFeedbackSubmissionCommand(new FeedbackSubmissionId(submissionId), @operator, reason), cancellationToken)
                .ConfigureAwait(false);
            return FeedbackResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return FeedbackResult.Fail(ex.Message);
        }
    }

    public async Task<FeedbackResult> ReplyAsync(
        Guid submissionId, string? text, OperatorContext @operator, string reason, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ReplyToFeedbackSubmissionHandler>();
        try
        {
            await handler
                .HandleAsync(new ReplyToFeedbackSubmissionCommand(new FeedbackSubmissionId(submissionId), text, @operator, reason), cancellationToken)
                .ConfigureAwait(false);
            return FeedbackResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return FeedbackResult.Fail(ex.Message);
        }
    }

    public async Task<FeedbackResult> LinkIssueAsync(
        Guid submissionId, int? issueNumber, OperatorContext @operator, string reason, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<LinkFeedbackSubmissionIssueHandler>();
        try
        {
            await handler
                .HandleAsync(
                    new LinkFeedbackSubmissionIssueCommand(new FeedbackSubmissionId(submissionId), issueNumber, @operator, reason),
                    cancellationToken)
                .ConfigureAwait(false);
            return FeedbackResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return FeedbackResult.Fail(ex.Message);
        }
    }
}
