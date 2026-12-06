// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Web.Relationships;

// «Шукаю», kind 2 (D52-X63c/X63d, #12156 layer 4): the row of «Потребує дії» of every teacher a space's open request reaches. A sweep, not a reaction to the publication: a teacher who adds the
// discipline or the city later is reached at the next tick, and the row is created once per (teacher, request) — a closed row never comes back, so an answer, a «Не цікаво» or an expiry is final.
// Whoever switched «Запити просторів» off (the push switch of the person) gets no row. Scoped: it composes Relationships, Practitioner, Platform and Notifications, so it lives in the host.
internal sealed class TeacherSeekSweep(
    ITeacherSeekRepository requests, TeacherSeekReach reach, IPractitionerProfileRepository profiles,
    IPlatformNotificationPreferenceRepository preferences, CreateActionItemHandler create, IReleaseFlagGate releases, TimeProvider clock)
{
    private const int PageSize = 200;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        if (!releases.IsEnabled(ReleaseFlags.RelationshipsSeekTeacher))
            return 0;

        var now = clock.GetUtcNow();
        var open = await requests.GetOpenAtAsync(now, cancellationToken).ConfigureAwait(false);
        var created = 0;
        var muted = new Dictionary<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId, bool>();
        foreach (var group in open.GroupBy(r => r.Discipline, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var teacher in await TeachersOfAsync(group.Key, cancellationToken).ConfigureAwait(false))
            {
                foreach (var request in group)
                {
                    if (!await reach.ReachesAsync(request, teacher, cancellationToken).ConfigureAwait(false))
                        continue;

                    if (!muted.TryGetValue(teacher.ActorId, out var off))
                        muted[teacher.ActorId] = off = await IsSwitchedOffAsync(teacher.ActorId, cancellationToken).ConfigureAwait(false);
                    if (off)
                        continue;

                    var added = await create.HandleAsync(
                        new CreateActionItemCommand(
                            null,
                            ActionItemRecipient.From(RecipientRef.ForActor(teacher.ActorId.Value)),
                            ActionItemType.TeacherSeekRequest,
                            ActionItemSubjectKind.TeacherSeekRequest,
                            request.Id.Value,
                            VisibleFromUtc: now,
                            DeadlineUtc: null,
                            ClassStartsAtUtc: null,
                            Now: now),
                        cancellationToken).ConfigureAwait(false);
                    if (added)
                        created++;
                }
            }
        }

        return created;
    }

    // «Запити просторів» is stored as the push preference of the key; no stored choice = on (the default of the gate).
    private async Task<bool> IsSwitchedOffAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actor, CancellationToken cancellationToken) =>
        await preferences.FindAsync(actor, PushSettingsCatalog.SpaceSeekKey, NotificationChannel.WebPush, cancellationToken).ConfigureAwait(false) is { IsEnabled: false };

    private async Task<IReadOnlyList<PractitionerProfile>> TeachersOfAsync(string discipline, CancellationToken cancellationToken)
    {
        var all = new List<PractitionerProfile>();
        while (true)
        {
            var page = await profiles.GetByDisciplineAsync(discipline, all.Count, PageSize, cancellationToken).ConfigureAwait(false);
            all.AddRange(page);
            if (page.Count < PageSize)
                return all;
        }
    }
}
