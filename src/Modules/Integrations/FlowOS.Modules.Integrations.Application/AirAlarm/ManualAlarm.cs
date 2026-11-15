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

/// <summary>
/// The marker «the host ended the alarm of this space», kept per space under its own provider name: while a map region reads red since BEFORE this instant, the space is not in an
/// alarm (an alarm is never ended automatically, so a map that never reports its all-clear needs the host's word). A region that turns red AFTER it is a new alarm and counts again.
/// </summary>
public static class HostEndedAlarm
{
    public const string Provider = "host-ended";
}

public sealed record EndSpaceAlarmCommand(TenantId TenantId, string ActorName);

/// <summary>
/// «Завершити тривогу» (boards ActualAlarmUnended / DeskActualAlarmUnended, DEC-229 item 6): the host ends the alarm of the space. It ends a manual alarm if one is in force and
/// records <see cref="HostEndedAlarm"/>, so a stale red on the map stops holding the space's classes. Nothing is notified (DEC-266). The caller checks who may press.
/// </summary>
public sealed class EndSpaceAlarmHandler(AlarmSignalReconciler reconciler, TimeProvider clock)
{
    public async Task HandleAsync(EndSpaceAlarmCommand command, CancellationToken cancellationToken)
    {
        var key = command.TenantId.Value.ToString();
        var now = clock.GetUtcNow();

        await reconciler.ReconcileAsync(new AlarmSnapshot(ManualAlarm.Provider, now, new Dictionary<string, AlarmLevel> { [key] = AlarmLevel.None }, command.ActorName), cancellationToken).ConfigureAwait(false);

        // The marker is «Red» while it stands; a second end of a LATER alarm has to move it, and the state only records a change, so it is cleared first and set a tick after.
        await reconciler.ReconcileAsync(new AlarmSnapshot(HostEndedAlarm.Provider, now, new Dictionary<string, AlarmLevel> { [key] = AlarmLevel.None }, command.ActorName), cancellationToken).ConfigureAwait(false);
        await reconciler.ReconcileAsync(new AlarmSnapshot(HostEndedAlarm.Provider, now.AddTicks(1), new Dictionary<string, AlarmLevel> { [key] = AlarmLevel.Red }, command.ActorName), cancellationToken).ConfigureAwait(false);
    }
}
