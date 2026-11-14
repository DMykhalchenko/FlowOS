// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Infrastructure.AirAlarm;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Scheduling;

/// <summary>What one sweep did.</summary>
public readonly record struct AlarmConsumerResult(int Entered, int Ended);

/// <summary>
/// #10378 / DEC-409 — the consumer of the alarm state: once a minute it reconciles the CLASSES with what the platform holds (a once-a-minute sweep and not an outbox handler,
/// owner 2026-11-14: it survives a restart and picks up a class that starts in the middle of an alarm). Composed in Web because it spans Integrations (the state), Platform (the
/// spaces and their cities) and Scheduling (the classes), and no module may reference another (#1904).
/// <para>
/// A space is IN an alarm when its region reads red on the map — unless the space chose «Лише вручну», in which case the map is not its own — or when its owner or an
/// administrator announced an alarm by hand and has not ended it. A class of a space in an alarm that is RUNNING or STARTS within <see cref="Window"/> goes into <c>Alarm</c> at that
/// minute, with its own <c>EnteredAtUtc</c> (DEC-273); a class in <c>Alarm</c> whose space is not in an alarm any more comes out. Yellow never holds a class. Nothing here notifies
/// anyone (DEC-266). The shelter rule of the space (DEC-359) is the existing handlers' business: this decides WHEN, they decide what an alarm does to the class.
/// </para>
/// <para>
/// Unknown is not «clear»: the state is what the database holds, which a source that is down leaves as it was, so a provider outage never ends an alarm and never starts one.
/// Not covered here: a class with no studio (its place comes from the class, not a space), and a space whose address names no region on the map.
/// </para>
/// </summary>
public sealed class AlarmConsumerSweeper(
    IReleaseFlagGate flags,
    IOptions<AirAlarmOptions> options,
    IAlarmStateReader states,
    ISpaceAlarmSourceRepository spaceSources,
    ITenantRepository tenants,
    ICityReference cities,
    IAlarmWindowSlotReader window,
    IAlarmedSlotReader alarmed,
    EnterSlotAlarmHandler enter,
    EndSlotAlarmHandler end,
    ILogger<AlarmConsumerSweeper> logger)
{
    /// <summary>A class is in the window when it is running now or starts within this long (owner 2026-11-14).</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(60);

    private const int TenantPage = 500;

    public async Task<AlarmConsumerResult> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.IntegrationsAirAlarmSource))
            return default;

        var state = await states.ReadAsync(options.Value.ActiveSource, cancellationToken).ConfigureAwait(false);
        var manualSpaces = await spaceSources.ListManualAsync(cancellationToken).ConfigureAwait(false);
        var inAlarm = await SpacesInAlarmAsync(state, manualSpaces, cancellationToken).ConfigureAwait(false);

        var entered = 0;
        foreach (var slot in await window.GetHoldableInWindowAsync(inAlarm, now, now + Window, cancellationToken).ConfigureAwait(false))
        {
            if (await TryAsync(() => enter.HandleAsync(new EnterSlotAlarmCommand(slot.TenantId, slot.Id), cancellationToken), "enter", slot.Id.Value))
                entered++;
        }

        var ended = 0;
        foreach (var slot in await alarmed.GetInAlarmAsync(cancellationToken).ConfigureAwait(false))
        {
            if (slot.TenantId is not { } space || inAlarm.Contains(space))
                continue;

            if (await TryAsync(() => end.HandleAsync(new EndSlotAlarmCommand(slot.TenantId, slot.Id), cancellationToken), "end", slot.Id.Value))
                ended++;
        }

        return new AlarmConsumerResult(entered, ended);
    }

    private async Task<HashSet<TenantId>> SpacesInAlarmAsync(ActiveAlarmState state, IReadOnlySet<TenantId> manualSpaces, CancellationToken cancellationToken)
    {
        var inAlarm = new HashSet<TenantId>();
        for (var skip = 0; ; skip += TenantPage)
        {
            var (items, total) = await tenants.ListActiveAsync(skip, TenantPage, cancellationToken).ConfigureAwait(false);
            foreach (var tenant in items)
            {
                var byMap = !manualSpaces.Contains(tenant.Id)
                    && cities.TryResolveLocality(tenant.AddressLocality, out var city)
                    && AlarmRegions.OfCity(city.Slug) is { } region
                    && region.Uids.Any(state.RedRegions.Contains);
                if (byMap || state.ManualRedSpaces.Contains(tenant.Id.Value))
                    inAlarm.Add(tenant.Id);
            }

            if (skip + TenantPage >= total || items.Count == 0)
                return inAlarm;
        }
    }

    // A class the aggregate refuses (a draft, a class that ended a moment ago, a class with no place) is SKIPPED, not failed: one such class must not stall the others. Any other
    // failure of one class is logged and the sweep goes on; the next minute asks again.
    private async Task<bool> TryAsync(Func<Task> action, string what, Guid slot)
    {
        try
        {
            await action().ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            logger.LogDebug("AlarmConsumer: {What} of class {Slot} skipped ({Code}).", what, slot, ex.Message);
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "AlarmConsumer: {What} of class {Slot} failed; the next sweep asks again.", what, slot);
            return false;
        }
    }
}
