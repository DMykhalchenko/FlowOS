// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Черга» (#2517, epic #2473) — the studio's waitlist, replacing the retired /admin/bookings/waitlist
// lookup form. A WINDOW over every status: status is what places a row (queued above «зараз», promoted and
// removed below), so filtering by it here would throw away the fact the cell is built on.
// #6294 — the Teacher facet reads the queues of the classes the teacher owns or leads (GetForTeacherAsync).
internal sealed class WaitlistFeedSource
{
    private readonly IWaitlistClient _waitlist;
    private readonly IStringLocalizer<PublicResource> _localizer;
    private readonly IPersonAvatarClient _personAvatar;

    public WaitlistFeedSource(IWaitlistClient waitlist, IStringLocalizer<PublicResource> localizer, IPersonAvatarClient personAvatar)
    {
        _waitlist = waitlist;
        _localizer = localizer;
        _personAvatar = personAvatar;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var entries = await _waitlist
            .GetInWindowAsync(tenantId, from, to, cancellationToken).ConfigureAwait(false);
        return await ProjectAsync(entries, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetForTeacherAsync(
        PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var entries = await _waitlist
            .GetForTeacherInWindowAsync(teacherActorId, from, to, cancellationToken).ConfigureAwait(false);
        return await ProjectAsync(entries, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<IEventFeedItem>> ProjectAsync(
        IReadOnlyList<WaitlistRowView> entries, CancellationToken cancellationToken)
    {
        var faces = await _personAvatar
            .GetManyAsync(
                [.. entries.Where(e => e.ClientActorId.HasValue).Select(e => new PlatformActorId(e.ClientActorId!.Value)).Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        return entries
            .Select(e => (IEventFeedItem)new WaitlistFeedItem(
                e, ContextLine(e), ClassTitle(e),
                e.ClientActorId is { } actorId && faces.TryGetValue(actorId, out var face) ? face : null))
            .ToList();
    }

    // "Daria Koval · 2nd in queue" for a queued entry; for a settled one the queue position is meaningless
    // (they are no longer in it), so the row says what happened instead.
    private string ContextLine(WaitlistRowView entry)
    {
        var who = string.IsNullOrWhiteSpace(entry.ClientName) ? _localizer["Achievement.UnknownClient"].Value : entry.ClientName;

        return entry.Status == nameof(Modules.Booking.Domain.Entities.WaitlistStatus.Queued)
            ? $"{who} · {_localizer["Waitlist.Position", entry.Position]}"
            : $"{who} · {LocalizeStatus(entry.Status)}";
    }

    // An unresolvable slot (deleted, or outside this tenant) must not render a blank row title: say that the
    // class is gone rather than showing an empty line the operator cannot act on.
    private string ClassTitle(WaitlistRowView entry) =>
        string.IsNullOrWhiteSpace(entry.ClassTitle)
            ? _localizer["Waitlist.UnknownClass"].Value
            : entry.ClassTitle;

    private string LocalizeStatus(string status)
    {
        var localized = _localizer[$"WaitlistStatus.{status}"];
        return localized.ResourceNotFound ? status : localized.Value;
    }
}
