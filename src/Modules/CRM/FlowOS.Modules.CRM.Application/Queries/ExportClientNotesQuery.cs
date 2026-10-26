// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Queries;

/// <summary>What a person takes with them about how studios have noted them (DEC-271 item 4, D25-K3): the private note of every space that holds one.</summary>
public sealed record ExportClientNotesQuery(PlatformActorId Person);

public sealed record ExportedClientNote(TenantId TenantId, ClientId ClientId, string Note);

public sealed class ExportClientNotesHandler
{
    private readonly IClientRepository _clients;

    public ExportClientNotesHandler(IClientRepository clients) => _clients = clients;

    // Read by the person's own link across every space, so a note is handed to the person it is about and never to
    // anyone else. The note stays invisible to the student in the app (DEC-257); this is the one place it leaves the space.
    public async Task<IReadOnlyList<ExportedClientNote>> HandleAsync(ExportClientNotesQuery query, CancellationToken cancellationToken)
    {
        var clients = await _clients.GetByLinkedActorAcrossTenantsAsync(query.Person, cancellationToken).ConfigureAwait(false);

        return clients
            .Where(c => !string.IsNullOrWhiteSpace(c.PrivateNote))
            .OrderBy(c => c.TenantId.Value)
            .ThenBy(c => c.Id.Value)
            .Select(c => new ExportedClientNote(c.TenantId, c.Id, c.PrivateNote!))
            .ToList();
    }
}
