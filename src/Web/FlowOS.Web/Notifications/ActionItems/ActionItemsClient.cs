// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// A row of «Потребує дії»: the item plus the name of the class it is about. The item stores a pointer, never the
// subject's state (INV of #7349), so the name is read here, at display time.
public sealed record ActionItemRow(ActionItemDto Item, string? Title, Guid? SlotId);

// «Потребує дії» (D14-H1, #7311): the open items the person can act on now. The list is the screen's single source —
// the badge of «Вхідні» counts through the same handler, so the number and the list cannot disagree (D24-Q14).
public interface IActionItemsClient
{
    Task<IReadOnlyList<ActionItemRow>> GetOpenAsync(
        Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken);
}

// Resolved per operation from a fresh scope (ADR-0014): the feed and the shell header read on the same circuit, and
// two overlapping reads on one DbContext is #2453.
public sealed class ActionItemsClient : IActionItemsClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _time;

    public ActionItemsClient(IServiceScopeFactory scopeFactory, TimeProvider time)
    {
        _scopeFactory = scopeFactory;
        _time = time;
    }

    public async Task<IReadOnlyList<ActionItemRow>> GetOpenAsync(
        Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var refs = await PersonalNotificationsClient.ResolveRecipientRefsAsync(sp, actorId, cancellationToken).ConfigureAwait(false);
        var reader = new ActionItemReader(new PlatformActorId(actorId), refs, [.. spaceIds.Select(id => new TenantId(id))]);

        var items = await sp.GetRequiredService<GetOpenActionsQueryHandler>()
            .HandleAsync(new GetOpenActionsQuery(reader, _time.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);

        var slots = sp.GetRequiredService<IScheduleSlotRepository>();
        var occurrences = sp.GetRequiredService<IActOccurrenceRepository>();

        var titles = new Dictionary<Guid, string?>();
        var rows = new List<ActionItemRow>(items.Count);
        foreach (var item in items)
        {
            var (title, slotId) = await ResolveClassAsync(item, slots, occurrences, titles, cancellationToken).ConfigureAwait(false);
            rows.Add(new ActionItemRow(item, title, slotId));
        }

        return rows;
    }

    // Slot and occurrence subjects name a class. The other kinds (a booking's payment, a hall request) have no resolver yet and
    // the row shows the verb alone and opens nothing — #7311 slice 2.
    private static async Task<(string? Title, Guid? SlotId)> ResolveClassAsync(
        ActionItemDto item, IScheduleSlotRepository slots, IActOccurrenceRepository occurrences, Dictionary<Guid, string?> titles,
        CancellationToken cancellationToken)
    {
        Guid slotId;
        switch (item.SubjectKind)
        {
            case ActionItemSubjectKind.Slot:
                slotId = item.SubjectId;
                break;

            case ActionItemSubjectKind.Occurrence:
                var occurrenceId = new ActOccurrenceId(item.SubjectId);
                var tenant = await occurrences.FindTenantOfAsync(occurrenceId, cancellationToken).ConfigureAwait(false);
                var occurrence = await occurrences.FindAsync(occurrenceId, tenant, cancellationToken).ConfigureAwait(false);
                if (occurrence is null)
                    return (null, null);
                slotId = occurrence.SlotId.Value;
                break;

            default:
                return (null, null);
        }

        // Several items can name one class; read it once per call.
        if (!titles.TryGetValue(slotId, out var title))
        {
            title = (await slots.FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false))?.Title;
            titles[slotId] = title;
        }

        return title is null ? (null, null) : (title, slotId);
    }
}
