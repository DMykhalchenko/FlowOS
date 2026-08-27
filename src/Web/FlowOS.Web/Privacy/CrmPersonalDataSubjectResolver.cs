// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Web.Privacy;

// The one place that knows both halves: that a projected record names a CRM client, and that a CRM
// client may be linked to a platform account (#4618). It lives in the composition root because that is
// the only layer permitted to know both — the projection must not depend on CRM, and CRM must not know
// the projection exists.
//
// A per-operation scope rather than a constructor-injected repository (ADR-0014): the caller is a
// background pass, but the same DbContext-sharing hazard applies, and the repository must not outlive
// the one question being asked.
public sealed class CrmPersonalDataSubjectResolver : IPersonalDataSubjectResolver
{
    private readonly IServiceScopeFactory _scopes;

    public CrmPersonalDataSubjectResolver(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<PlatformActorId?> ResolveClientAsync(
        TenantId tenantId,
        Guid clientId,
        CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var clients = scope.ServiceProvider.GetRequiredService<IClientRepository>();

        // Read INSIDE the tenant that the event arrived with — an ordinary scoped lookup, not the
        // cross-tenant question. FindAsync takes the tenant precisely so it cannot be anything else.
        var client = await clients
            .FindAsync(new ClientId(clientId), tenantId, cancellationToken)
            .ConfigureAwait(false);

        // Null covers both "no such client" and "a client nobody signed in behind", and the caller
        // treats them the same because they have the same consequence: these records belong in no
        // export. Distinguishing them would only invite a retry loop against the second one.
        return client?.LinkedActorId;
    }
}
