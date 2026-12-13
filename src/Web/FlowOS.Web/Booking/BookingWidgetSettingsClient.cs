// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Application.Quotas;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Localization;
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

public sealed class BookingWidgetSettingsClient : IBookingWidgetSettingsClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public BookingWidgetSettingsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<BookingWidgetSettingsView> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var quota = scope.ServiceProvider.GetRequiredService<WidgetSiteQuota>();
        var isPro = await scope.ServiceProvider.GetRequiredService<IProEntitlementQuery>()
            .IsProAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var settings = await scope.ServiceProvider.GetRequiredService<GetBookingWidgetSettingsQueryHandler>()
            .HandleAsync(new GetBookingWidgetSettingsQuery(tenantId), cancellationToken).ConfigureAwait(false);
        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>()
            .FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var reading = quota.LimitsOn ? await quota.ReadAsync(tenantId, settings.Origins.Count, cancellationToken).ConfigureAwait(false) : (WidgetSiteQuotaReading?)null;
        var pickers = await ReadPickersAsync(scope.ServiceProvider, tenantId, cancellationToken).ConfigureAwait(false);
        return new BookingWidgetSettingsView(isPro || quota.LimitsOn, tenant?.Slug, settings, reading, pickers);
    }

    // A failed read of the lists leaves the row without options; it never takes the whole group down (the code and the sites do not need them).
    private static async Task<WidgetPickers> ReadPickersAsync(IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        try
        {
            var halls = await services.GetRequiredService<IHallRepository>().GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
            var teachers = await services.GetRequiredService<IStudioInstructorRepository>().GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
            var disciplines = await services.GetRequiredService<ITenantTaughtDisciplinesReader>().GetAsync(tenantId, cancellationToken).ConfigureAwait(false);
            var taxonomy = services.GetRequiredService<IDisciplineTaxonomyReader>().GetAll();
            return new WidgetPickers(
                [.. halls.OrderBy(h => h.Name, StringComparer.CurrentCultureIgnoreCase).Select(h => new WidgetPickOption(h.Id.Value.ToString(), h.Name))],
                [.. teachers.OrderBy(t => t.DisplayName, StringComparer.CurrentCultureIgnoreCase).Select(t => new WidgetPickOption(t.Id.Value.ToString(), t.DisplayName))],
                [.. disciplines.Select(d => new WidgetPickOption(d, DisciplineDisplayName.Resolve(d, taxonomy))).OrderBy(o => o.Label, StringComparer.CurrentCultureIgnoreCase)]);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return WidgetPickers.Empty;
        }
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
