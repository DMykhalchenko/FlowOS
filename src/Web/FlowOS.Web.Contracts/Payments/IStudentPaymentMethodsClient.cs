// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

public interface IStudentPaymentMethodsClient
{
    Task<bool> HasStoredPaymentMethodsAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    /// The caller's own Active stored cards (Revoked rows are never re-shown — INV-PAY-007/008), for the
    /// student «Оплата» settings list. Empty when the actor has no linked CRM client in this tenant.
    Task<IReadOnlyList<StoredPaymentMethodDto>> GetStoredMethodsAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    /// Revokes one of the caller's own stored cards. Returns false (a no-op) when the actor has no
    /// linked client or the method is not one of that client's own — the revoke command is client-scoped,
    /// so a card belonging to another client in the same tenant is StoredMethodNotFound (#2364/DEC-067).
    Task<bool> RevokeStoredMethodAsync(Guid tenantId, Guid actorId, Guid methodId, CancellationToken cancellationToken);
}
