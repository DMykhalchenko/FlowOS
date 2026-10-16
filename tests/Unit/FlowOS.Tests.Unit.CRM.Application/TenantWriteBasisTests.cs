// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

// ADR-0025 item 3 / D24-A0-1 / DEC-153 — the tenant half of «may this space write to this person».
public sealed class TenantWriteBasisTests
{
    private static readonly TenantId Studio = TenantId.New();
    private readonly FakeClientRepository _clients = new();
    private readonly PlatformActorId _person = PlatformActorId.New();

    private TenantWriteBasis Basis() => new(_clients);

    private async Task<Client> LinkedClientAsync(TenantId tenant, PlatformActorId actor)
    {
        var client = Client.CreateLinked(tenant, actor, "client@example.com", "Олена Коваль");
        await _clients.AddAsync(client, CancellationToken.None);
        return client;
    }

    [Fact]
    public async Task LinkedClientOfTheStudio_IsABasis()
    {
        await LinkedClientAsync(Studio, _person);

        Assert.True(await Basis().IsLinkedClientAsync(Studio, _person, default));
    }

    // Tenant isolation: being a client of one studio gives the OTHER studio no right to write.
    [Fact]
    public async Task ClientOfAnotherStudio_IsNotABasis()
    {
        await LinkedClientAsync(TenantId.New(), _person);

        Assert.False(await Basis().IsLinkedClientAsync(Studio, _person, default));
    }

    // ADR-0025 item 5 — a person with no linked client has no conversation with a studio.
    [Fact]
    public async Task PersonWithNoLinkedClient_IsNotABasis()
    {
        await LinkedClientAsync(Studio, PlatformActorId.New());

        Assert.False(await Basis().IsLinkedClientAsync(Studio, _person, default));
    }

    [Fact]
    public async Task ClientTheStudioBlocked_IsNotABasis()
    {
        var client = await LinkedClientAsync(Studio, _person);
        client.Block();

        Assert.False(await Basis().IsLinkedClientAsync(Studio, _person, default));
    }

    // An inactive client is still the studio's client: the relationship has not ended.
    [Fact]
    public async Task InactiveClient_IsStillABasis()
    {
        var client = await LinkedClientAsync(Studio, _person);
        client.Inactivate();

        Assert.True(await Basis().IsLinkedClientAsync(Studio, _person, default));
    }

    // Erase clears the link, so an erased client can no longer be found by the person — and the basis follows.
    [Fact]
    public async Task ErasedClient_IsNotABasis()
    {
        var client = await LinkedClientAsync(Studio, _person);
        client.Erase(DateTimeOffset.UtcNow);

        Assert.False(await Basis().IsLinkedClientAsync(Studio, _person, default));
    }
}
