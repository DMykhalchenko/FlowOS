// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.PlatformAdmin;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.PlatformAdmin;

// Reads a studio's connections for someone who is NOT the studio (ADR-0022 §3), hence the [CrossTenantRead]
// interface. Projected in SQL so CredentialRef and the payout destination are never even materialised.
public sealed class PlatformAdminPaymentConnectionRepository : IPlatformAdminPaymentConnectionRepository
{
    private readonly PaymentsDbContext _db;

    public PlatformAdminPaymentConnectionRepository(PaymentsDbContext db) => _db = db;

    // Kind is compared as well as Id: a studio id and a practitioner id are both Guids (see
    // PaymentProviderConnectionRepository), and this must never return a person's connection for a studio.
    public async Task<IReadOnlyList<StudioPaymentConnection>> ListForStudioAsync(Guid studioId, CancellationToken cancellationToken)
        => await _db.PaymentProviderConnections.AsNoTracking()
            .Where(c => c.Owner.Kind == ConnectionOwnerKind.Studio && c.Owner.Id == studioId)
            .OrderBy(c => c.Provider).ThenBy(c => c.Id) // #11449 — a provider connected, disconnected and connected again is two rows
            .Select(c => new StudioPaymentConnection(
                c.Provider, c.Status, c.ConnectedAt, c.DisconnectedAt, c.LastVerifiedAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}
