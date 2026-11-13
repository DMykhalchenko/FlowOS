// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Security;

/// <summary>
/// «Is the person on this circuit the OWNER of that space» — the check a Blazor client makes before it does an owner-only thing (the tariff and the
/// invoices, the payment providers; DEC-257). A client runs inside the circuit and no HTTP pipeline stands in front of it, so the choke point is the
/// method itself. An unnamed person, or a failed read, answers «no» — never a wider answer than the rule gives.
/// </summary>
public interface ISpaceOwnerGuard
{
    Task<bool> IsOwnerOfAsync(TenantId space, CancellationToken cancellationToken);
}

// Scoped to the circuit (it reads the circuit's own AuthenticationStateProvider), and asks ISpaceOwnership from a fresh child scope (ADR-0014).
public sealed class SpaceOwnerGuard : ISpaceOwnerGuard
{
    // The circuit's own provider, asked for at the moment of the question rather than held: this type is reached from components (the settings tree), and a Scoped non-Web dependency held in a
    // constructor is what the scope-isolation guard (ADR-0014) refuses. `IServiceProvider` here IS the circuit's scope, so the answer is the same person.
    private readonly IServiceProvider _circuit;
    private readonly IServiceScopeFactory _scopeFactory;

    public SpaceOwnerGuard(IServiceProvider circuit, IServiceScopeFactory scopeFactory)
    {
        _circuit = circuit;
        _scopeFactory = scopeFactory;
    }

    public async Task<bool> IsOwnerOfAsync(TenantId space, CancellationToken cancellationToken)
    {
        try
        {
            var state = await _circuit.GetRequiredService<AuthenticationStateProvider>().GetAuthenticationStateAsync().ConfigureAwait(false);
            if (!Guid.TryParse(state.User.FindFirst(FlowClaimTypes.PlatformActorId)?.Value, out var actor))
                return false;

            await using var scope = _scopeFactory.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ISpaceOwnership>()
                .IsOwnerAsync(new PlatformActorId(actor), space, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }
}
