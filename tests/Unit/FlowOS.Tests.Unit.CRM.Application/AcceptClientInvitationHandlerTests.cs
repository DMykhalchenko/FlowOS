// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

// #8596, INV-CRM-004 — the invitation handshake after the client was blocked.
public sealed class AcceptClientInvitationHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private sealed class FakeInvitationRepository : IClientInvitationRepository
    {
        private readonly List<ClientInvitation> _store = [];

        public Task<ClientInvitation?> FindByTokenAsync(InvitationToken token, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(i => i.Token == token));

        public Task<ClientInvitation?> FindPendingForClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(i => i.TenantId == tenantId && i.ClientId == clientId && i.AcceptedAt is null));

        public Task AddAsync(ClientInvitation invitation, CancellationToken cancellationToken)
        {
            _store.Add(invitation);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static async Task<(FakeClientRepository Clients, FakeInvitationRepository Invitations, Client Client, string Token)> InvitedClientAsync()
    {
        var clients = new FakeClientRepository();
        var invitations = new FakeInvitationRepository();
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        await clients.AddAsync(client, CancellationToken.None);

        var token = await new InviteClientAsStudentHandler(clients, invitations, FixedTimeProvider.At20260115)
            .HandleAsync(new InviteClientAsStudentCommand(Tenant, client.Id), CancellationToken.None);

        return (clients, invitations, client, token.Value);
    }

    [Fact]
    public async Task Accept_ClientBlockedAfterInvite_IsRefused_AndTheClientStaysUnlinked()
    {
        var (clients, invitations, client, token) = await InvitedClientAsync();
        client.Block();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AcceptClientInvitationHandler(clients, invitations, FixedTimeProvider.At20260115)
                .HandleAsync(new AcceptClientInvitationCommand(token, PlatformActorId.New()), CancellationToken.None));

        Assert.Equal("crm.client_blocked", ex.Message);
        Assert.Null(client.LinkedActorId);
    }

    [Fact]
    public async Task Accept_ActiveClient_LinksIt()
    {
        var (clients, invitations, client, token) = await InvitedClientAsync();
        var actor = PlatformActorId.New();

        await new AcceptClientInvitationHandler(clients, invitations, FixedTimeProvider.At20260115)
            .HandleAsync(new AcceptClientInvitationCommand(token, actor), CancellationToken.None);

        Assert.Equal(actor, client.LinkedActorId);
    }

    [Fact]
    public async Task Invite_BlockedClient_IsRefused()
    {
        var clients = new FakeClientRepository();
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Block();
        await clients.AddAsync(client, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new InviteClientAsStudentHandler(clients, new FakeInvitationRepository(), FixedTimeProvider.At20260115)
                .HandleAsync(new InviteClientAsStudentCommand(Tenant, client.Id), CancellationToken.None));

        Assert.Equal("crm.client_blocked", ex.Message);
    }
}
