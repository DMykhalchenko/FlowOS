// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #7249 — the four writes of the «Віджет запису» settings group. Each row of that group commits
// itself (page-canon §5b rule 4), so there is one command per row rather than one "save the form".
public sealed record AddBookingWidgetOriginCommand(TenantId TenantId, string Origin);

public sealed record RemoveBookingWidgetOriginCommand(TenantId TenantId, string Origin);

public sealed record SetBookingWidgetColourCommand(TenantId TenantId, string ColourHex);

public sealed record SetBookingWidgetFirstStepCommand(TenantId TenantId, WidgetFirstStep FirstStep);

public sealed class UpdateBookingWidgetSettingsHandler
{
    private readonly IBookingWidgetSettingsRepository _settings;
    private readonly IProEntitlementQuery _entitlements;
    private readonly TimeProvider _clock;

    public UpdateBookingWidgetSettingsHandler(
        IBookingWidgetSettingsRepository settings, IProEntitlementQuery entitlements, TimeProvider? clock = null)
    {
        _settings = settings;
        _entitlements = entitlements;
        _clock = clock ?? TimeProvider.System;
    }

    public Task<BookingWidgetSettingsDto> HandleAsync(
        AddBookingWidgetOriginCommand command, CancellationToken cancellationToken)
    {
        var origin = WidgetOrigin.Parse(command.Origin);
        return ChangeAsync(command.TenantId, (settings, now) => settings.AddOrigin(origin, now), cancellationToken);
    }

    // Removing a site switches the widget OFF there, so it is the one write a lapsed-Pro studio may
    // still make: refusing it would leave a site allowed that its owner is trying to disallow.
    public Task<BookingWidgetSettingsDto> HandleAsync(
        RemoveBookingWidgetOriginCommand command, CancellationToken cancellationToken)
    {
        var origin = WidgetOrigin.Parse(command.Origin);
        return ChangeAsync(
            command.TenantId, (settings, now) => settings.RemoveOrigin(origin, now), cancellationToken, requirePro: false);
    }

    public Task<BookingWidgetSettingsDto> HandleAsync(
        SetBookingWidgetColourCommand command, CancellationToken cancellationToken)
    {
        var colour = WidgetColour.Parse(command.ColourHex);
        return ChangeAsync(command.TenantId, (settings, now) => settings.SetColour(colour, now), cancellationToken);
    }

    public Task<BookingWidgetSettingsDto> HandleAsync(
        SetBookingWidgetFirstStepCommand command, CancellationToken cancellationToken) =>
        ChangeAsync(command.TenantId, (settings, now) => settings.SetFirstStep(command.FirstStep, now), cancellationToken);

    private async Task<BookingWidgetSettingsDto> ChangeAsync(
        TenantId tenantId,
        Action<BookingWidgetSettings, DateTimeOffset> change,
        CancellationToken cancellationToken,
        bool requirePro = true)
    {
        if (requirePro && !await _entitlements.IsProAsync(tenantId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);

        var now = _clock.GetUtcNow();
        var settings = await _settings.GetOrCreateAsync(tenantId, now, cancellationToken).ConfigureAwait(false);
        change(settings, now);
        await _settings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return GetBookingWidgetSettingsQueryHandler.ToDto(settings);
    }
}
