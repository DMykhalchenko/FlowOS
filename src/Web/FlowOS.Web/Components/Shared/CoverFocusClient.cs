// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Components.Shared;

/// <summary>
/// D52-G1, DEC-424 — writes the point the owner touched on the cover of a gallery (x, y in 0…1). Kept apart from the two settings clients on purpose:
/// both are implemented by many hand-written fakes, and one more member on them would be a change to every one of those for a single call.
/// A scope per call, like every Web client (ADR-0014).
/// </summary>
public interface ICoverFocusClient
{
    Task SetPractitionerCoverFocusAsync(PlatformActorId actorId, double x, double y, CancellationToken cancellationToken);

    Task SetSpaceCoverFocusAsync(TenantId tenantId, double x, double y, CancellationToken cancellationToken);
}

public sealed class CoverFocusClient : ICoverFocusClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public CoverFocusClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task SetPractitionerCoverFocusAsync(PlatformActorId actorId, double x, double y, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetCoverFocusHandler>();
        await handler.HandleAsync(new SetCoverFocusCommand(actorId, x, y), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetSpaceCoverFocusAsync(TenantId tenantId, double x, double y, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetTenantCoverFocusHandler>();
        await handler.HandleAsync(new SetTenantCoverFocusCommand(tenantId, x, y), cancellationToken).ConfigureAwait(false);
    }
}
