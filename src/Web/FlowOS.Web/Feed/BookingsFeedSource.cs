// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Бронювання» (#2536, epic #2473) — the studio's bookings, replacing the retired /admin/bookings screen
// (which showed nothing until a client was picked). Every status: status marks the row and decides whether
// it can still be cancelled; it does not select which rows exist.
internal sealed class BookingsFeedSource
{
    private readonly IBookingAdminClient _bookings;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public BookingsFeedSource(IBookingAdminClient bookings, IStringLocalizer<PublicResource> localizer)
    {
        _bookings = bookings;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var bookings = await _bookings
            .GetInWindowAsync(tenantId, from, to, cancellationToken).ConfigureAwait(false);

        return bookings
            .Select(b => (IEventFeedItem)new BookingFeedItem(b, ContextLine(b), ClassTitle(b)))
            .ToList();
    }

    private string ContextLine(TenantBookingView b)
    {
        var who = b.ClientDisplayName ?? _localizer["Achievement.UnknownClient"].Value;
        return $"{who} · {LocalizeStatus(b.Status)}";
    }

    // A booking whose class has been deleted must not render a blank title the operator cannot act on.
    private string ClassTitle(TenantBookingView b) =>
        string.IsNullOrWhiteSpace(b.ClassTitle) ? _localizer["Waitlist.UnknownClass"].Value : b.ClassTitle;

    private string LocalizeStatus(string status)
    {
        var localized = _localizer[$"BookingStatus.{status}"];
        return localized.ResourceNotFound ? status : localized.Value;
    }
}
