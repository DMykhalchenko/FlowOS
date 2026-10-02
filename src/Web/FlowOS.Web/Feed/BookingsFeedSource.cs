// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Бронювання» (#2536, epic #2473) — the studio's bookings, replacing the retired /admin/bookings screen
// (which showed nothing until a client was picked). Every status: status marks the row and decides whether
// it can still be cancelled; it does not select which rows exist.
// #6294 — WHOSE bookings is the worn facet's question, as with «Сторінки» (#5013): Host reads the studio's,
// Teacher reads those of the classes the teacher owns or leads (GetForTeacherAsync).
internal sealed class BookingsFeedSource
{
    private readonly IBookingAdminClient _bookings;
    private readonly IStringLocalizer<PublicResource> _localizer;
    private readonly IPersonAvatarClient _personAvatar;

    public BookingsFeedSource(IBookingAdminClient bookings, IStringLocalizer<PublicResource> localizer, IPersonAvatarClient personAvatar)
    {
        _bookings = bookings;
        _localizer = localizer;
        _personAvatar = personAvatar;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var bookings = await _bookings
            .GetInWindowAsync(tenantId, from, to, cancellationToken).ConfigureAwait(false);
        return await ProjectAsync(bookings, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetForTeacherAsync(
        PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var bookings = await _bookings
            .GetForTeacherInWindowAsync(teacherActorId, from, to, cancellationToken).ConfigureAwait(false);
        return await ProjectAsync(bookings, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<IEventFeedItem>> ProjectAsync(
        IReadOnlyList<TenantBookingView> bookings, CancellationToken cancellationToken)
    {
        var faces = await _personAvatar
            .GetManyAsync(
                [.. bookings.Where(b => b.ClientActorId.HasValue).Select(b => new PlatformActorId(b.ClientActorId!.Value)).Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        return bookings
            .Select(b => (IEventFeedItem)new BookingFeedItem(
                b, ClientName(b), ClassTitle(b),
                b.ClientActorId is { } actorId && faces.TryGetValue(actorId, out var face) ? face : null,
                LocalizeStatus(b.Status)))
            .ToList();
    }

    // #6845 — the best name the booking view carries: BookingAdminClient already resolved the CRM name (client
    // subjects) or the profile name (venue-less ones); a blank result reads «Невідомий клієнт».
    private string ClientName(TenantBookingView b) =>
        string.IsNullOrWhiteSpace(b.ClientDisplayName) ? _localizer["Achievement.UnknownClient"].Value : b.ClientDisplayName;

    // A booking whose class has been deleted must not render a blank title the operator cannot act on.
    private string ClassTitle(TenantBookingView b) =>
        string.IsNullOrWhiteSpace(b.ClassTitle) ? _localizer["Waitlist.UnknownClass"].Value : b.ClassTitle;

    private string LocalizeStatus(string status)
    {
        var localized = _localizer[$"BookingStatus.{status}"];
        return localized.ResourceNotFound ? status : localized.Value;
    }
}
