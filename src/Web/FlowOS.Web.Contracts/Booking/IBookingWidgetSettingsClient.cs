// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Application.Quotas;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

// IsPro and the studio's public slug travel with the settings, so the «Віджет запису» group renders its
// locked state and its code snippet from one read.
//
// D52-X66 (#12216): IsPro answers «may the studio use the widget» — true for every studio with the limits on. `Quota` is the declared sites against the
// free plan's limit, null while the limits are off or the studio has none.
//
// #7636 — `Pickers` is what the «Що показати» row offers: the space's halls, its teachers (the roster of instructors a class can name) and the disciplines its classes carry.
public sealed record BookingWidgetSettingsView(bool IsPro, string? Slug, BookingWidgetSettingsDto Settings, WidgetSiteQuotaReading? Quota = null, WidgetPickers? Pickers = null);

public sealed record WidgetPickOption(string Value, string Label);

public sealed record WidgetPickers(IReadOnlyList<WidgetPickOption> Halls, IReadOnlyList<WidgetPickOption> Teachers, IReadOnlyList<WidgetPickOption> Disciplines)
{
    public static readonly WidgetPickers Empty = new([], [], []);
}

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
