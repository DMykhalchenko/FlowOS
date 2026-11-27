// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Application.Outbox;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Conversion;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Privacy;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>
/// The count behind one row of the platform home (#5972). <see cref="Open"/> is <c>null</c> when the count
/// could not be computed — unknown is not zero, and the page renders the two differently.
/// <see cref="IsLowerBound"/> is set when the read that produced the count was capped and hit its cap: the
/// real figure is at least this many, and a capped list that reads as complete is a false completeness.
/// </summary>
public sealed record PlatformQueueCount(int? Open, int? Overdue, bool IsLowerBound = false)
{
    public static PlatformQueueCount Unknown { get; } = new(null, null);

    public bool IsKnown => Open is not null;
}

/// <summary>
/// One count per work queue that exists in the product, each answered independently so a module that does
/// not answer degrades its own row and not the page.
/// </summary>
/// <remarks>
/// Neither method throws for a failed read: a failure IS the answer «unknown». A queue whose feature is not
/// built yet has no method here on purpose — absent is not zero (spec: docs/ui/pages/platform/home/spec.md).
/// </remarks>
public interface IPlatformWorkQueueClient
{
    Task<PlatformQueueCount> CountPrivacyRequestsAsync(CancellationToken cancellationToken);

    Task<PlatformQueueCount> CountConversionLeadsAsync(CancellationToken cancellationToken);

    Task<PlatformQueueCount> CountFeedbackAsync(CancellationToken cancellationToken);

    // #5987 — the stuck-outbox-events count. No Overdue concept: this is a live queue, not a window
    // (same reasoning /platform/audit gives for having no window).
    Task<PlatformQueueCount> CountStuckOutboxMessagesAsync(CancellationToken cancellationToken);
}

// Each count resolves its handler from a fresh DI child scope rather than constructor-injecting it, so two
// counts running at once never share (and race on) the one circuit-scoped DbContext (#2453, ADR-0014).
public sealed class PlatformWorkQueueClient : IPlatformWorkQueueClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PlatformWorkQueueClient> _logger;

    public PlatformWorkQueueClient(IServiceScopeFactory scopeFactory, ILogger<PlatformWorkQueueClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<PlatformQueueCount> CountPrivacyRequestsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<GetPrivacyRequestQueueQueryHandler>();
            var queue = await handler
                .HandleAsync(new GetPrivacyRequestQueueQuery(DateTimeOffset.UtcNow), cancellationToken)
                .ConfigureAwait(false);

            var open = queue.Where(r => r.Status == nameof(PrivacyRequestStatus.Requested)).ToList();
            var now = DateTimeOffset.UtcNow;
            var overdue = open.Count(r => now - r.RequestedAtUtc >= PrivacyResponseDeadlines.FulfilmentPromise);
            // The repository returns open rows FIRST, then a resolved tail, all under one cap — so the open count
            // is cut short only when open rows alone fill the cap, not when the whole page does.
            return new PlatformQueueCount(open.Count, overdue, IsLowerBound: open.Count >= GetPrivacyRequestQueueQueryHandler.Limit);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Counting the open privacy requests for the platform home failed");
            return PlatformQueueCount.Unknown;
        }
    }

    public async Task<PlatformQueueCount> CountConversionLeadsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<GetConversionLeadsByStatusQueryHandler>();
            var leads = await handler
                .HandleAsync(new GetConversionLeadsByStatusQuery(ConversionLeadStatus.Unanswered), cancellationToken)
                .ConfigureAwait(false);
            return new PlatformQueueCount(
                leads.Count, Overdue: null, IsLowerBound: leads.Count >= GetConversionLeadsByStatusQueryHandler.Limit);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Counting the unanswered conversion leads for the platform home failed");
            return PlatformQueueCount.Unknown;
        }
    }

    public async Task<PlatformQueueCount> CountFeedbackAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            // The queue is «Звернення» (D52-X41): the threads nobody has answered (new) and the ones that wrote again (waiting). The feedbacks of the earlier queue
            // that are still open are reached from its last row and do not count here.
            var handler = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Conversations.Application.Queries.SupportInboxHandler>();
            var page = await handler
                .HandleAsync(new FlowOS.Modules.Conversations.Application.Queries.SupportInboxQuery(), cancellationToken)
                .ConfigureAwait(false);
            return new PlatformQueueCount(page.NewCount + page.WaitingCount, Overdue: null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Counting the open feedback messages for the platform home failed");
            return PlatformQueueCount.Unknown;
        }
    }

    public async Task<PlatformQueueCount> CountStuckOutboxMessagesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<ListStuckOutboxMessagesQueryHandler>();
            var messages = await handler
                .HandleAsync(new ListStuckOutboxMessagesQuery(), cancellationToken)
                .ConfigureAwait(false);
            return new PlatformQueueCount(messages.Count, Overdue: null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Counting stuck outbox messages for the platform home failed");
            return PlatformQueueCount.Unknown;
        }
    }
}
