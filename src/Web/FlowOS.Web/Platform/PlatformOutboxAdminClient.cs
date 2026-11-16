// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Outbox;
using FlowOS.Web.Security;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>Either the requeue landed, or the domain's own dot-namespaced key the page localizes —
/// including <c>platform.outbox.forbidden</c>, set by THIS client before the handler is ever called
/// (same defense-in-depth shape as <see cref="MetricsAdminClient.GetPaymentFunnelAsync"/>).</summary>
public sealed record OutboxActionResult(bool Success, string? ErrorCode)
{
    public static OutboxActionResult Ok() => new(true, null);

    public static OutboxActionResult Fail(string errorCode) => new(false, errorCode);
}

/// <summary>
/// #5987 — the stuck-outbox-events page's data door (spec: docs/ui/pages/platform/outbox/spec.md →
/// Behaviour). Read/write asymmetry per DEC-138: the list read has no separate role check here (the
/// page's own IPlatformRoleGate.IsAtLeastSupportAsync gate is the enforcement, same as every other
/// /platform/* list); the requeue is Admin-only and checked HERE, before the handler is ever called —
/// a requeue re-invokes arbitrary handlers with real side effects, the stronger of the two existing
/// precedents in this codebase (page-render-only vs. client-enforced).
/// </summary>
public interface IPlatformOutboxAdminClient
{
    Task<MetricSection<IReadOnlyList<StuckOutboxMessageView>>> ListStuckAsync(CancellationToken cancellationToken);

    Task<OutboxActionResult> RequeueAsync(
        Guid messageId, string reason, OperatorContext @operator, ClaimsPrincipal caller, CancellationToken cancellationToken);
}

// ADR-0014: every operation resolves what it needs from a FRESH IServiceScopeFactory child scope.
public sealed class PlatformOutboxAdminClient : IPlatformOutboxAdminClient
{
    public const string ErrorForbidden = "platform.outbox.forbidden";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IPlatformRoleGate _roles;
    private readonly ILogger<PlatformOutboxAdminClient> _logger;

    public PlatformOutboxAdminClient(
        IServiceScopeFactory scopeFactory, IPlatformRoleGate roles, ILogger<PlatformOutboxAdminClient> logger)
    {
        _scopeFactory = scopeFactory;
        _roles = roles;
        _logger = logger;
    }

    public async Task<MetricSection<IReadOnlyList<StuckOutboxMessageView>>> ListStuckAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<ListStuckOutboxMessagesQueryHandler>();
            var messages = await handler
                .HandleAsync(new ListStuckOutboxMessagesQuery(), cancellationToken)
                .ConfigureAwait(false);
            return MetricSection<IReadOnlyList<StuckOutboxMessageView>>.Ok(messages);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Listing stuck outbox messages for the platform outbox page failed");
            return MetricSection<IReadOnlyList<StuckOutboxMessageView>>.Unknown();
        }
    }

    public async Task<OutboxActionResult> RequeueAsync(
        Guid messageId, string reason, OperatorContext @operator, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        // Checked BEFORE the handler is ever called — a Support/Operator caller never causes a
        // handler to be re-invoked, let alone a message to be reset.
        if (!await _roles.IsAtLeastAdminAsync(caller).ConfigureAwait(false))
            return OutboxActionResult.Fail(ErrorForbidden);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RequeueOutboxMessageHandler>();
        try
        {
            await handler
                .RequeueAsync(new RequeueOutboxMessageCommand(@operator, messageId, reason), cancellationToken)
                .ConfigureAwait(false);
            return OutboxActionResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // platform.outbox.{not_found,not_stuck,requeue_unsafe_subscriber,reason_required} reach the page as codes
            // it localizes. Filtered, not a bare catch of the type (#2453 — the shared-DbContext hazard
            // this predicate exists to guard against, same as SubscriptionAdminClient's own callers).
            return OutboxActionResult.Fail(ex.Message);
        }
    }
}
