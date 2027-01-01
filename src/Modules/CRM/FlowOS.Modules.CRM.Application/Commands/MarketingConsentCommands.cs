// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Commands;

// DEC-281 item 2 (D28-B2, K4) — «Новини простору», the space's own consent to its mailings.

public sealed record GiveMarketingConsentCommand(TenantId TenantId, ClientId ClientId, int Version, MarketingConsentChannel Channel, MarketingConsentBasis Basis);

public sealed class GiveMarketingConsentHandler
{
    private readonly IClientRepository _clients;
    private readonly TimeProvider _clock;

    public GiveMarketingConsentHandler(IClientRepository clients, TimeProvider clock)
    {
        _clients = clients;
        _clock = clock;
    }

    public async Task HandleAsync(GiveMarketingConsentCommand command, CancellationToken cancellationToken)
    {
        var client = await _clients.FindAsync(command.ClientId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Crm.ClientNotFound);

        client.GiveMarketingConsent(command.Version, command.Channel, command.Basis, _clock.GetUtcNow());
        await _clients.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

// Withdrawn by a link in the message — a person without an account has no actor, so the client row itself is what the link names. Takes effect at once; a client that is gone or never consented answers
// the same quiet success, so a link cannot be used to learn who is on a list. The refusal is remembered (DEC-457): a switch left on later does not subscribe the person again.
public sealed record WithdrawMarketingConsentCommand(TenantId TenantId, ClientId ClientId);

public sealed class WithdrawMarketingConsentHandler
{
    private readonly IClientRepository _clients;
    private readonly TimeProvider _clock;

    public WithdrawMarketingConsentHandler(IClientRepository clients, TimeProvider clock)
    {
        _clients = clients;
        _clock = clock;
    }

    public async Task HandleAsync(WithdrawMarketingConsentCommand command, CancellationToken cancellationToken)
    {
        var client = await _clients.FindAsync(command.ClientId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (client?.MarketingConsent is null)
            return;

        client.WithdrawMarketingConsent(_clock.GetUtcNow());
        await _clients.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
