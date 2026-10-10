// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

// #7249 — a studio's booking-widget settings. An absent row is a studio that never opened the section:
// no site declared (so the widget renders nowhere), the default colour, discipline first.
// Entitlement is NOT decided here: the settings survive a lapsed Pro plan, and whether the widget may
// render is the reader's question (the embed route, #7250), asked of IProEntitlementQuery.
public sealed record GetBookingWidgetSettingsQuery(TenantId TenantId);

public sealed class GetBookingWidgetSettingsQueryHandler
{
    private readonly IBookingWidgetSettingsRepository _settings;

    public GetBookingWidgetSettingsQueryHandler(IBookingWidgetSettingsRepository settings) => _settings = settings;

    public async Task<BookingWidgetSettingsDto> HandleAsync(
        GetBookingWidgetSettingsQuery query, CancellationToken cancellationToken)
    {
        var settings = await _settings.FindByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return ToDto(settings);
    }

    internal static BookingWidgetSettingsDto ToDto(BookingWidgetSettings? settings)
    {
        if (settings is null)
            return new BookingWidgetSettingsDto([], WidgetColour.Default.Hex, WidgetColour.Default.InkHex, WidgetFirstStep.Discipline);

        var colour = settings.Colour;
        return new BookingWidgetSettingsDto(
            settings.Origins.Select(o => o.Value).ToList(), colour.Hex, colour.InkHex, settings.FirstStep);
    }
}
