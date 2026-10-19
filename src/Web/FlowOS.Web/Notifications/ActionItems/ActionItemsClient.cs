// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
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
    Task<IReadOnlyList<ActionItemRow>> GetOpenAsync(Guid actorId, CancellationToken cancellationToken);
}

// Resolved per operation from a fresh scope (ADR-0014): the feed and the shell header read on the same circuit, and
// two overlapping reads on one DbContext is #2453.
//
// The spaces are read from the ACCOUNT (ISpaceAuthority.GetSpacesOfAsync, #8024), not from the claim of the role the person
// is acting in: «Потребує дії» about one studio of three is a wrong answer, and a teacher's facet carries no tenant at all.
//
// The class names are resolved by COMPOSITION here, one batched read per module and never one per row; a module's batch query
// lives in that module's Application and no module references another (owner ruling 2026-10-19, #7311 slice 2b).
public sealed class ActionItemsClient : IActionItemsClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _time;

    public ActionItemsClient(IServiceScopeFactory scopeFactory, TimeProvider time)
    {
        _scopeFactory = scopeFactory;
        _time = time;
    }

    public async Task<IReadOnlyList<ActionItemRow>> GetOpenAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var actor = new PlatformActorId(actorId);

        var refs = await PersonalNotificationsClient.ResolveRecipientRefsAsync(sp, actorId, cancellationToken).ConfigureAwait(false);
        var spaces = await sp.GetRequiredService<ISpaceAuthority>().GetSpacesOfAsync(actor, cancellationToken).ConfigureAwait(false);
        var reader = new ActionItemReader(actor, refs, spaces);

        var items = await sp.GetRequiredService<GetOpenActionsQueryHandler>()
            .HandleAsync(new GetOpenActionsQuery(reader, _time.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);
        if (items.Count == 0)
            return [];

        var slotOf = await ResolveSlotsAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var titles = await sp.GetRequiredService<IScheduleSlotTitleLookup>()
            .GetTitlesAsync([.. slotOf.Values.Distinct().Select(id => new ScheduleSlotId(id))], cancellationToken)
            .ConfigureAwait(false);

        return [.. items.Select(item => RowOf(item, slotOf, titles))];
    }

    // The class (slot id) each item is about, for the subjects that name one: a Slot is the class itself, an Occurrence belongs to one.
    // The other kinds (a booking's payment, a hall request) have no resolver yet — their rows show the verb alone and are not controls.
    private static async Task<Dictionary<Guid, Guid>> ResolveSlotsAsync(
        IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var slotOf = new Dictionary<Guid, Guid>();
        foreach (var item in items.Where(i => i.SubjectKind == ActionItemSubjectKind.Slot))
            slotOf[item.Id] = item.SubjectId;

        var occurrences = items.Where(i => i.SubjectKind == ActionItemSubjectKind.Occurrence).ToList();
        if (occurrences.Count > 0)
        {
            var slots = await sp.GetRequiredService<IActOccurrenceSlotLookup>()
                .GetSlotIdsAsync([.. occurrences.Select(i => new ActOccurrenceId(i.SubjectId)).Distinct()], cancellationToken)
                .ConfigureAwait(false);
            foreach (var item in occurrences)
                if (slots.TryGetValue(new ActOccurrenceId(item.SubjectId), out var slotId))
                    slotOf[item.Id] = slotId;
        }

        return slotOf;
    }

    private static ActionItemRow RowOf(ActionItemDto item, Dictionary<Guid, Guid> slotOf, IReadOnlyDictionary<ScheduleSlotId, string> titles) =>
        slotOf.TryGetValue(item.Id, out var slotId) && titles.TryGetValue(new ScheduleSlotId(slotId), out var title)
            ? new ActionItemRow(item, title, slotId)
            : new ActionItemRow(item, null, null);
}
