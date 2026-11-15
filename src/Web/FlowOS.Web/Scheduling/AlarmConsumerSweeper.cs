// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Infrastructure.AirAlarm;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Scheduling;

/// <summary>What one sweep did.</summary>
public readonly record struct AlarmConsumerResult(int Entered, int Ended, int ItemsOpened = 0, int ItemsClosed = 0);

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
    CreateActionItemHandler createItem,
    ResolveActionItemsHandler resolveItem,
    IActionItemRepository items,
    ILogger<AlarmConsumerSweeper> logger)
{
    /// <summary>A class is in the window when it is running now or starts within this long (owner 2026-11-14).</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(60);

    /// <summary>An alarm that has run this long with no all-clear raises «відбій не надійшов» for the host (DEC-229 item 6, owner 2026-10-28). The alarm itself is never ended automatically.</summary>
    public static readonly TimeSpan UnendedAfter = TimeSpan.FromHours(3);

    private const int TenantPage = 500;

    public async Task<AlarmConsumerResult> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.IntegrationsAirAlarmSource))
            return default;

        var state = await states.ReadAsync(options.Value.ActiveSource, cancellationToken).ConfigureAwait(false);
        var manualSpaces = await spaceSources.ListManualAsync(cancellationToken).ConfigureAwait(false);
        var inAlarm = await SpacesInAlarmAsync(state, manualSpaces, now, cancellationToken).ConfigureAwait(false);

        var entered = 0;
        foreach (var slot in await window.GetHoldableInWindowAsync(inAlarm.Keys, now, now + Window, cancellationToken).ConfigureAwait(false))
        {
            if (await TryAsync(() => enter.HandleAsync(new EnterSlotAlarmCommand(slot.TenantId, slot.Id), cancellationToken), "enter", slot.Id.Value))
                entered++;
        }

        var ended = 0;
        foreach (var slot in await alarmed.GetInAlarmAsync(cancellationToken).ConfigureAwait(false))
        {
            if (slot.TenantId is not { } space || inAlarm.ContainsKey(space))
                continue;

            if (await TryAsync(() => end.HandleAsync(new EndSlotAlarmCommand(slot.TenantId, slot.Id), cancellationToken), "end", slot.Id.Value))
                ended++;
        }

        var (opened, closed) = await SweepItemsAsync(inAlarm, now, cancellationToken).ConfigureAwait(false);
        return new AlarmConsumerResult(entered, ended, opened, closed);
    }

    // «Відбій не надійшов»: a space whose alarm has run for UnendedAfter gets the item (creating one that is open already is a no-op); an item of a space that is no longer in an alarm — the
    // map cleared, a manual all-clear, the host's «Завершити тривогу» — is closed. A space that is in an alarm for less than the threshold keeps whatever it has.
    private async Task<(int Opened, int Closed)> SweepItemsAsync(IReadOnlyDictionary<TenantId, DateTimeOffset> inAlarm, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var opened = 0;
        foreach (var (space, since) in inAlarm.Where(a => now - a.Value >= UnendedAfter))
        {
            _ = await TryAsync(async () =>
                {
                    if (await createItem.HandleAsync(
                            new CreateActionItemCommand(space, ActionItemRecipient.ForSpace(space), ActionItemType.AlarmUnended, ActionItemSubjectKind.Space, space.Value, since + UnendedAfter, null, null, now),
                            cancellationToken).ConfigureAwait(false))
                        opened++;
                }, "item-open", space.Value).ConfigureAwait(false);
        }

        var closed = 0;
        foreach (var subject in await items.GetOpenSubjectIdsAsync(ActionItemType.AlarmUnended, ActionItemSubjectKind.Space, cancellationToken).ConfigureAwait(false))
        {
            if (inAlarm.ContainsKey(new TenantId(subject)))
                continue;

            _ = await TryAsync(async () => closed += await resolveItem.HandleAsync(new ResolveActionItemsCommand(ActionItemType.AlarmUnended, ActionItemSubjectKind.Space, subject, now), cancellationToken).ConfigureAwait(false), "item-close", subject).ConfigureAwait(false);
        }

        return (opened, closed);
    }

    private async Task<Dictionary<TenantId, DateTimeOffset>> SpacesInAlarmAsync(ActiveAlarmState state, IReadOnlySet<TenantId> manualSpaces, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var inAlarm = new Dictionary<TenantId, DateTimeOffset>();
        for (var skip = 0; ; skip += TenantPage)
        {
            var (items, total) = await tenants.ListActiveAsync(skip, TenantPage, cancellationToken).ConfigureAwait(false);
            foreach (var tenant in items)
            {
                DateTimeOffset? since = null;
                if (!manualSpaces.Contains(tenant.Id)
                    && cities.TryResolveLocality(tenant.AddressLocality, out var city)
                    && AlarmRegions.OfCity(city.Slug) is { } region
                    && region.Uids.Where(state.RedRegions.Contains).ToList() is { Count: > 0 } red)
                {
                    // The host ended this alarm: a red that began before the end no longer holds the space; a region that turned red after it is a new alarm.
                    var redSince = red.Select(uid => state.RedSinceOrEmpty.TryGetValue(uid, out var at) ? at : now).ToList();
                    if (!state.HostEndedOrEmpty.TryGetValue(tenant.Id.Value, out var endedAt) || redSince.Max() > endedAt)
                        since = redSince.Min();
                }

                if (state.ManualRedSpaces.Contains(tenant.Id.Value))
                {
                    var manualAt = state.ManualSinceOrEmpty.TryGetValue(tenant.Id.Value, out var at) ? at : now;
                    since = since is { } byMap && byMap < manualAt ? byMap : manualAt;
                }

                if (since is { } begun)
                    inAlarm[tenant.Id] = begun;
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
