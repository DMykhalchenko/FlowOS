// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.CRM;

// Who may read and write the note about a student (DEC-271, D25-S4): the owner and the administrators of the space (DEC-257), nobody else.
// A viewer the circuit cannot name, or a failed read of the permission, answers «no» — never a wider answer than the rule gives.
public interface IClientNoteAccess
{
    Task<bool> CanAccessAsync(TenantId space, PlatformActorId? viewer, CancellationToken cancellationToken);
}

// SCOPE-ISOLATED (ADR-0014): the card asks beside other reads on the circuit's DbContext.
public sealed class ClientNoteAccess : IClientNoteAccess
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ClientNoteAccess(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<bool> CanAccessAsync(TenantId space, PlatformActorId? viewer, CancellationToken cancellationToken)
    {
        if (viewer is not { } actor)
            return false;

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ISpaceAuthority>()
                .IsOwnerOrAdminAsync(actor, space, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }
}
