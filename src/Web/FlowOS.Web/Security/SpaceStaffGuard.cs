// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Security;

/// <summary>
/// «Does the person on this circuit work in that space» (DEC-279 D27-A2) — the check a Blazor client makes before it reads or changes a space's lists. A client runs inside the circuit and
/// no HTTP pipeline stands in front of it, so the choke point is the method itself: the <see cref="AuthorizationPolicies.StudioStaff"/> role (an owner and an administrator both hold it)
/// AND the space is the one in the person's own <c>tenant_id</c> claim. A single claim is no longer enough. An unnamed person, or a failed read, answers «no».
/// </summary>
public interface ISpaceStaffGuard
{
    Task<bool> IsStaffOfAsync(TenantId space, CancellationToken cancellationToken);
}

public sealed class SpaceStaffGuard : ISpaceStaffGuard
{
    // The circuit's own provider, asked for at the moment of the question rather than held (see SpaceOwnerGuard).
    private readonly IServiceProvider _circuit;

    public SpaceStaffGuard(IServiceProvider circuit) => _circuit = circuit;

    public async Task<bool> IsStaffOfAsync(TenantId space, CancellationToken cancellationToken)
    {
        try
        {
            var state = await _circuit.GetRequiredService<AuthenticationStateProvider>().GetAuthenticationStateAsync().ConfigureAwait(false);
            var user = state.User;
            if (!Guid.TryParse(user.FindFirst(FlowClaimTypes.TenantIdSnakeCase)?.Value, out var claimed) || claimed != space.Value)
                return false;

            return (await _circuit.GetRequiredService<IAuthorizationService>()
                .AuthorizeAsync(user, null, AuthorizationPolicies.StudioStaff).ConfigureAwait(false)).Succeeded;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }
}
