// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

public interface IStoredPaymentMethodRepository
{
    Task<StoredPaymentMethod?> FindAsync(StoredPaymentMethodId id, TenantId tenantId, CancellationToken cancellationToken);
    // Looked up by TokenHash, not ProviderToken — the token is encrypted at rest (non-deterministic
    // per encryption) so equality on the ciphertext would never match a resave of the same raw token.
    Task<StoredPaymentMethod?> FindActiveByTokenHashAsync(
        TenantId tenantId, PaymentClientId clientId, PaymentProvider provider, string tokenHash, CancellationToken cancellationToken);
    Task<IReadOnlyList<StoredPaymentMethod>> GetByClientAsync(TenantId tenantId, PaymentClientId clientId, CancellationToken cancellationToken);
    // A cheap existence check for UI gating (e.g. the student «Оплата» settings category) — avoids
    // materializing every stored method just to answer a boolean.
    Task<bool> HasActiveMethodAsync(TenantId tenantId, PaymentClientId clientId, CancellationToken cancellationToken);
    // Persists a newly-created StoredPaymentMethod, returning false (instead of throwing) if it
    // violates the DB's filtered unique index on active (tenant, client, provider, token) — the real
    // guard against two concurrent webhook deliveries for the same card both passing
    // FindActiveByTokenAsync before either commits (mirrors NotificationRepository.TryAddAsync).
    Task<bool> TryAddAsync(StoredPaymentMethod method, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
