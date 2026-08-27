// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Privacy;

/// <summary>Answers which account, if any, a tenant-local client belongs to.</summary>
/// <remarks>
/// <para>A port, because the answer is CRM's knowledge and the projection is not CRM's business
/// (#4618). The adapter lives in the composition root, which is the one place allowed to know both.</para>
///
/// <para>The direction matters. This asks (tenant, client) → account, which is an ordinary read inside
/// one tenant's scope. The opposite direction — account → every tenant they are a client of — is the
/// cross-tenant question this whole design exists to avoid asking; CRM does expose it
/// (<c>GetByLinkedActorAcrossTenantsAsync</c>, #2659, for notification settings), and the projection
/// deliberately does not use it.</para>
///
/// <para>A null answer is an ordinary outcome, not a failure: a client who never signed up belongs to
/// no account, and their records belong in nobody's export.</para>
/// </remarks>
public interface IPersonalDataSubjectResolver
{
    Task<PlatformActorId?> ResolveClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
}
