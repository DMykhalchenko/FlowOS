// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.Tenants;

public interface ITenantStatusQuery
{
    Task<TenantStatus?> GetStatusAsync(TenantId tenantId, CancellationToken cancellationToken);

    // #3745 — the booking-acceptance gate, for a caller (Booking, Telegram) that cannot reference the
    // Platform module's Tenant aggregate directly. Delegates to Tenant.IsBookingOpen so every caller reads
    // the same rule; a tenant that no longer exists is never bookable.
    Task<bool> IsBookingOpenAsync(TenantId tenantId, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}
