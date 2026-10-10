// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

// IsPro and the studio's public slug travel with the settings, so the «Віджет запису» group renders its
// locked state and its code snippet from one read.
public sealed record BookingWidgetSettingsView(bool IsPro, string? Slug, BookingWidgetSettingsDto Settings);

// #7249 — the settings group's reads and writes. Every operation resolves its handler from a fresh DI
// child scope (ADR-0014): the group renders inside IntegrationsSettingsBody, whose own load runs
// concurrently on the same circuit, and a shared DbContext would race it (#2453).
public interface IBookingWidgetSettingsClient
{
    Task<BookingWidgetSettingsView> GetAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<BookingWidgetSettingsDto> AddOriginAsync(TenantId tenantId, string origin, CancellationToken cancellationToken);
    Task<BookingWidgetSettingsDto> RemoveOriginAsync(TenantId tenantId, string origin, CancellationToken cancellationToken);
    Task<BookingWidgetSettingsDto> SetColourAsync(TenantId tenantId, string colourHex, CancellationToken cancellationToken);
    Task<BookingWidgetSettingsDto> SetFirstStepAsync(TenantId tenantId, WidgetFirstStep firstStep, CancellationToken cancellationToken);
}

public sealed class BookingWidgetSettingsClient : IBookingWidgetSettingsClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public BookingWidgetSettingsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<BookingWidgetSettingsView> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var isPro = await scope.ServiceProvider.GetRequiredService<IProEntitlementQuery>()
            .IsProAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var settings = await scope.ServiceProvider.GetRequiredService<GetBookingWidgetSettingsQueryHandler>()
            .HandleAsync(new GetBookingWidgetSettingsQuery(tenantId), cancellationToken).ConfigureAwait(false);
        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>()
            .FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return new BookingWidgetSettingsView(isPro, tenant?.Slug, settings);
    }

    public Task<BookingWidgetSettingsDto> AddOriginAsync(TenantId tenantId, string origin, CancellationToken cancellationToken)
        => UpdateAsync(h => h.HandleAsync(new AddBookingWidgetOriginCommand(tenantId, origin), cancellationToken));

    public Task<BookingWidgetSettingsDto> RemoveOriginAsync(TenantId tenantId, string origin, CancellationToken cancellationToken)
        => UpdateAsync(h => h.HandleAsync(new RemoveBookingWidgetOriginCommand(tenantId, origin), cancellationToken));

    public Task<BookingWidgetSettingsDto> SetColourAsync(TenantId tenantId, string colourHex, CancellationToken cancellationToken)
        => UpdateAsync(h => h.HandleAsync(new SetBookingWidgetColourCommand(tenantId, colourHex), cancellationToken));

    public Task<BookingWidgetSettingsDto> SetFirstStepAsync(TenantId tenantId, WidgetFirstStep firstStep, CancellationToken cancellationToken)
        => UpdateAsync(h => h.HandleAsync(new SetBookingWidgetFirstStepCommand(tenantId, firstStep), cancellationToken));

    private async Task<BookingWidgetSettingsDto> UpdateAsync(
        Func<UpdateBookingWidgetSettingsHandler, Task<BookingWidgetSettingsDto>> run)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<UpdateBookingWidgetSettingsHandler>()).ConfigureAwait(false);
    }
}
