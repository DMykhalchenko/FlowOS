// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Booking.Infrastructure.Persistence;

public sealed class BookingWidgetSettingsRepository : IBookingWidgetSettingsRepository
{
    private readonly BookingDbContext _db;

    public BookingWidgetSettingsRepository(BookingDbContext db) => _db = db;

    public Task<BookingWidgetSettings?> FindByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.BookingWidgetSettings.FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);

    // INSERT … ON CONFLICT DO NOTHING, then read: the database, not a find-then-insert in memory, decides who
    // creates the row. The literals are BookingWidgetSettings.Create's own defaults, which the persistence
    // test compares against so the two cannot drift apart unnoticed.
    public async Task<BookingWidgetSettings> GetOrCreateAsync(
        TenantId tenantId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var defaultColour = WidgetColour.Default.Hex;
        var defaultStep = nameof(WidgetFirstStep.Discipline);
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO booking.booking_widget_settings (tenant_id, colour_hex, first_step, updated_at, origins)
            VALUES ({tenantId.Value}, {defaultColour}, {defaultStep}, {now}, ARRAY[]::text[])
            ON CONFLICT (tenant_id) DO NOTHING
            """,
            cancellationToken).ConfigureAwait(false);

        return await _db.BookingWidgetSettings
            .FirstAsync(s => s.TenantId == tenantId, cancellationToken).ConfigureAwait(false);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
