// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>
/// #7553 / D34-O1 — the two counts of «Потребує уваги» that no work-queue count already gives: notifications that failed for good in
/// the last day, and spaces that are suspended. Counts only; each is read from a fresh child scope and fails on its own (ADR-0014).
/// </summary>
public interface IPlatformAttentionClient
{
    Task<OperabilitySection<int>> GetDeliveryFailuresAsync(CancellationToken cancellationToken);

    Task<OperabilitySection<int>> GetSuspendedSpacesAsync(CancellationToken cancellationToken);
}

public sealed class PlatformAttentionClient : IPlatformAttentionClient
{
    // «За останню добу»: a failure older than that is a record, not something that waits for the operator now.
    public static readonly TimeSpan DeliveryWindow = TimeSpan.FromDays(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;
    private readonly ILogger<PlatformAttentionClient> _logger;

    public PlatformAttentionClient(IServiceScopeFactory scopeFactory, TimeProvider clock, ILogger<PlatformAttentionClient> logger)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
        _logger = logger;
    }

    public async Task<OperabilitySection<int>> GetDeliveryFailuresAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var now = _clock.GetUtcNow();
            var outcomes = await scope.ServiceProvider.GetRequiredService<GetNotificationDeliveryOutcomesForOperatorHandler>()
                .HandleAsync(new GetNotificationDeliveryOutcomesForOperatorQuery(now - DeliveryWindow, now), cancellationToken)
                .ConfigureAwait(false);
            return OperabilitySection<int>.Ok(outcomes.FailedFinally);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Counting the day's failed notifications for the platform home failed");
            return OperabilitySection<int>.Unknown();
        }
    }

    public async Task<OperabilitySection<int>> GetSuspendedSpacesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var counts = await scope.ServiceProvider.GetRequiredService<GetStudioStatusCountsQueryHandler>()
                .HandleAsync(new GetStudioStatusCountsQuery(), cancellationToken).ConfigureAwait(false);
            return OperabilitySection<int>.Ok(counts.TryGetValue(TenantStatus.Suspended, out var suspended) ? suspended : 0);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Counting suspended spaces for the platform home failed");
            return OperabilitySection<int>.Unknown();
        }
    }
}
