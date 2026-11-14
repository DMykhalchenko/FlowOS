// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Integrations.Infrastructure.AirAlarm;

/// <summary>
/// The one platform poll of the air-alarm source: reads the ACTIVE adapter once and reconciles what it says with the held state. Exactly
/// one adapter is read — the one <see cref="AirAlarmOptions.ActiveSource"/> names; the others are never asked and never compared.
/// A failed or unchanged read does nothing, so a provider that is down can never produce an alarm.
/// </summary>
public sealed class AirAlarmPoller(
    IEnumerable<IAlarmSignalSource> sources,
    IServiceScopeFactory scopes,
    IReleaseFlagGate flags,
    IOptions<AirAlarmOptions> options,
    IAlarmSourceHealth health,
    TimeProvider clock,
    ILogger<AirAlarmPoller> logger)
{
    public async Task<int> PollAsync(CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.IntegrationsAirAlarmSource))
            return 0;

        var active = options.Value.ActiveSource;
        var source = sources.SingleOrDefault(s => string.Equals(s.Provider, active, StringComparison.Ordinal));
        if (source is null)
        {
            logger.LogError("The air-alarm source {Source} has no registered adapter; nothing is read.", active);
            return 0;
        }

        var result = await source.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (result.Outcome == AlarmReadOutcome.Failed)
            health.RecordFailure(clock.GetUtcNow());
        else
            health.RecordSuccess(clock.GetUtcNow());

        if (result.Outcome != AlarmReadOutcome.Snapshot || result.Snapshot is null)
            return 0;

        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AlarmSignalReconciler>()
            .ReconcileAsync(result.Snapshot, cancellationToken).ConfigureAwait(false);
    }
}
