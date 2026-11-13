// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Security;

/// <summary>
/// DEC-257 / #7435 — the person is the OWNER of the space they act in. An administrator holds the Host role and passes every StudioStaff gate;
/// the tariff and the invoices, the payment providers and deleting the space ask this one on top, so «not for administrators» is a refusal
/// on the server, not a button left out.
/// </summary>
public sealed class SpaceOwnerRequirement : IAuthorizationRequirement;

// Singleton on purpose, and each answer resolves ISpaceOwnership from a FRESH scope: a circuit's authorization service is shared by every
// component on screen, and a DbContext resolved here would be the one they race on (ADR-0014).
public sealed class SpaceOwnerAuthorizationHandler : AuthorizationHandler<SpaceOwnerRequirement>
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SpaceOwnerAuthorizationHandler(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, SpaceOwnerRequirement requirement)
    {
        if (!Guid.TryParse(context.User.FindFirst(FlowClaimTypes.PlatformActorId)?.Value, out var actor)
            || !Guid.TryParse(context.User.FindFirst(FlowClaimTypes.TenantIdSnakeCase)?.Value, out var tenant))
        {
            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var ownership = scope.ServiceProvider.GetRequiredService<ISpaceOwnership>();
        if (await ownership.IsOwnerAsync(new PlatformActorId(actor), new TenantId(tenant), CancellationToken.None).ConfigureAwait(false))
            context.Succeed(requirement);
    }
}
