// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Embed;

public sealed class BookingWidgetClient : IBookingWidgetClient
{
    internal static readonly TimeSpan Window = TimeSpan.FromDays(14);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IReleaseFlagGate _flags;
    private readonly TimeProvider _clock;

    public BookingWidgetClient(IServiceScopeFactory scopeFactory, IReleaseFlagGate flags, TimeProvider? clock = null)
    {
        _scopeFactory = scopeFactory;
        _flags = flags;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<BookingWidgetView?> GetAsync(string slug, CancellationToken cancellationToken, BookingWidgetFilter? filter = null)
    {
        if (!_flags.IsEnabled(ReleaseFlags.BookingEmbedWidget) || string.IsNullOrWhiteSpace(slug))
            return null;

        // A fresh child scope (ADR-0014): the page's own circuit must never share a DbContext with this read.
        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var now = _clock.GetUtcNow();

        var tenant = await services.GetRequiredService<ITenantRepository>()
            .FindBySlugAsync(slug, cancellationToken).ConfigureAwait(false);
        if (tenant is null || tenant.Status != TenantStatus.Active || !tenant.IsBookingOpen(now))
            return null;

        // D52-X66 (#12216): with the limits on the widget serves every studio, on every site it has declared; without them, a Pro one.
        if (!await services.GetRequiredService<FlowOS.Modules.Booking.Application.Quotas.WidgetSiteQuota>()
                .MayUseAsync(tenant.Id, cancellationToken).ConfigureAwait(false))
            return null;

        var settings = await services.GetRequiredService<GetBookingWidgetSettingsQueryHandler>()
            .HandleAsync(new GetBookingWidgetSettingsQuery(tenant.Id), cancellationToken).ConfigureAwait(false);

        // The SAME read /s/{slug}/classes shows (ADR-0024 §9): the widget discloses nothing a public page
        // does not. Seats come back counted at this moment and are never stored.
        var (_, slots, _) = await services.GetRequiredService<IPublicScheduleClient>()
            .GetPublicCalendarAsync(tenant.Slug, now, now + Window, cancellationToken).ConfigureAwait(false);

        var classes = slots
            .Where(s => s.Status == PublicClassStatus.Open && s.BookedCount < s.Capacity && s.StartUtc > now)
            .OrderBy(s => s.StartUtc)
            .ThenBy(s => s.Id) // #11449
            .Select(s => new BookingWidgetClass(
                s.Id, s.Title, s.StartUtc, s.EndUtc, s.Capacity, s.BookedCount, s.PriceKopecks,
                s.InstructorId,
                string.IsNullOrWhiteSpace(s.InstructorName) ? null : s.InstructorName,
                string.IsNullOrEmpty(s.TeacherAvatarRef) ? null : $"/media/{s.TeacherAvatarRef}",
                string.IsNullOrWhiteSpace(s.Discipline) ? null : s.Discipline,
                Online: s.Format == "Online",
                Individual: s.EventType == "Individual",
                Confidential: s.Confidential,
                HallId: s.HallId))
            .Where(c => filter is null || filter.Matches(c))
            .ToList();

        var (colour, ink) = WidgetColours.For(settings.ColourHex, settings.InkHex, tenant.Accent);
        return new BookingWidgetView(
            tenant.Slug, tenant.Name, colour, ink, settings.FirstStep, classes);
    }
}
