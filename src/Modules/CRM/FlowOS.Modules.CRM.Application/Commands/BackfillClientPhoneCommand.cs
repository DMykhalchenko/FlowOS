// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Commands;

// #5608 — the retroactive half of #5503's copy-on-link fix. Client.Link backfills Phone from the actor's
// confirmed number only at the moment it is called, so a client linked before #5503 shipped — or whose
// account phone was confirmed only after linking — never received that backfill and Link is never
// re-invoked on an existing link. This command re-runs the same idempotent backfill lazily, from the
// card read path, reusing Client.Link's own guard: it never overwrites a studio-typed Phone, only fills
// a blank one.
public sealed record BackfillClientPhoneCommand(TenantId TenantId, ClientId ClientId, PlatformActorId ActorId, string Phone);

public sealed class BackfillClientPhoneHandler
{
    private readonly IClientRepository _clients;

    public BackfillClientPhoneHandler(IClientRepository clients) => _clients = clients;

    public async Task HandleAsync(BackfillClientPhoneCommand command, CancellationToken cancellationToken)
    {
        var client = await _clients.FindAsync(command.ClientId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (client is null) return;

        client.Link(command.ActorId, command.Phone);
        await _clients.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
