// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;

namespace FlowOS.Modules.Booking.Application.Queries;

public interface IBookingWidgetSettingsRepository
{
    Task<BookingWidgetSettings?> FindByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);

    // Returns the studio's row, creating it with the defaults when it does not exist yet. Atomic against a
    // concurrent first write: two admins making a studio's first change must both end up on the ONE row,
    // not race a find-then-insert into a primary-key violation that loses the second change.
    Task<BookingWidgetSettings> GetOrCreateAsync(TenantId tenantId, DateTimeOffset now, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
