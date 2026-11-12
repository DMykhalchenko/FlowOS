// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Tenants;

/// <summary>
/// DEC-401 / #10222 — which studios the platform keeps out of every PUBLIC surface: those whose account is a review
/// account. The fact is DERIVED from the owning account (no field on <c>Tenant</c> to disagree with it), and it
/// holds for as long as the account is marked — an expired review account's studio stays hidden, so a lapse never
/// publishes anything. Revoking the account ends the withholding.
/// </summary>
public interface IWithheldTenants
{
    /// <summary>The members of <paramref name="candidateIds"/> that are withheld.</summary>
    Task<IReadOnlySet<TenantId>> WithheldAmongAsync(IReadOnlyCollection<TenantId> candidateIds, CancellationToken cancellationToken);

    Task<bool> IsWithheldAsync(TenantId tenantId, CancellationToken cancellationToken);

    /// <summary>True when <paramref name="actorId"/> is the review account that owns <paramref name="tenantId"/> — the one
    /// viewer to whom a withheld studio still exists (the reviewer must be able to reach it).</summary>
    Task<bool> IsReviewAccountOfAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken);
}
