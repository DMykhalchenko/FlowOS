// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.AirAlarm;

/// <summary>The provider name an alarm announced BY HAND travels under: «Provider = manual and the space's own region» (blueprint, the manual signal); its region id is the space's tenant id.</summary>
public static class ManualAlarm
{
    public const string Provider = "manual";
}

/// <summary>An alarm the owner or an administrator announced by hand and has not ended.</summary>
public sealed record ManualAlarmView(DateTimeOffset SinceUtc, string? ActorName);

/// <param name="Active"><see langword="true"/> «Оголосити тривогу», <see langword="false"/> «Відбій».</param>
public sealed record AnnounceSpaceAlarmCommand(TenantId TenantId, bool Active, string ActorName);

/// <summary>
/// «Оголосити тривогу» / «Відбій» by hand (boards AlarmManual, AlarmManualOn): the SAME path as any source — a snapshot of the provider «manual» with the space's own region —
/// so the inbox, the idempotence and the event are the reconciler's, and the consumer treats it like any other alarm. Who may press is the caller's check (owner and administrators,
/// never the platform operator). A manual alarm is ended only by a manual «Відбій»: the map's all-clear leaves it.
/// </summary>
public sealed class AnnounceSpaceAlarmHandler(AlarmSignalReconciler reconciler, TimeProvider clock)
{
    public Task<int> HandleAsync(AnnounceSpaceAlarmCommand command, CancellationToken cancellationToken) =>
        reconciler.ReconcileAsync(
            new AlarmSnapshot(
                ManualAlarm.Provider,
                clock.GetUtcNow(),
                new Dictionary<string, AlarmLevel> { [command.TenantId.Value.ToString()] = command.Active ? AlarmLevel.Red : AlarmLevel.None },
                command.ActorName),
            cancellationToken);
}
