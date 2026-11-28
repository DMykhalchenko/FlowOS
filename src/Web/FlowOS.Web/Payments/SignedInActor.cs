// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using Microsoft.AspNetCore.Components.Authorization;

namespace FlowOS.Web.Payments;

// Who is signed in on a circuit, asked of the circuit's own scope at the moment of a key press (a scoped dependency is never held, ADR-0014). Null when there is no one to ask.
public static class SignedInActor
{
    public static async Task<PlatformActorId?> OfAsync(IServiceProvider? circuit)
    {
        if (circuit?.GetService<AuthenticationStateProvider>() is not { } signedIn)
            return null;

        var user = (await signedIn.GetAuthenticationStateAsync().ConfigureAwait(false)).User;
        return Guid.TryParse(user.FindFirst(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId)?.Value, out var id) ? new PlatformActorId(id) : null;
    }
}
