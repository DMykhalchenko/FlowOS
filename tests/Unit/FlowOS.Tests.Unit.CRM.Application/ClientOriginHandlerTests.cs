// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

// DEC-277 D27-S1 (#8286, step 2) — the tag «Звідки» is written by the path that CREATES the client, and by nothing else.
public sealed class ClientOriginHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task HostTypedClient_IsManual()
    {
        var clients = new FakeClientRepository();

        var dto = await new CreateClientHandler(clients).HandleAsync(
            new CreateClientCommand(Tenant, "Олена", "Коваль", "olena@example.test", null, GdprConsentGiven: true),
            CancellationToken.None);

        Assert.Equal(nameof(ClientOrigin.Manual), dto.Origin);
    }

    [Fact]
    public async Task UnlinkedGuest_IsGuest()
    {
        var clients = new FakeClientRepository();

        var id = await new ResolveOrCreateUnlinkedClientHandler(clients).HandleAsync(
            new ResolveOrCreateUnlinkedClientCommand(Tenant, "Олена", "Коваль", "+380501234567", GdprConsentGiven: true),
            CancellationToken.None);

        Assert.Equal(ClientOrigin.Guest, (await clients.FindAsync(id, Tenant, CancellationToken.None))!.Origin);
    }

    // The command records the origin its caller names and NOTHING when the caller names none — never a guess that would
    // stay on the row for good.
    [Theory]
    [InlineData(ClientOrigin.Booking)]
    [InlineData(ClientOrigin.ConductorPhone)]
    [InlineData(ClientOrigin.Membership)]
    public async Task LinkedClient_RecordsTheOriginTheCallerNames(ClientOrigin origin)
    {
        var clients = new FakeClientRepository();

        var id = await new ResolveOrCreateLinkedClientHandler(clients).HandleAsync(
            new ResolveOrCreateLinkedClientCommand(Tenant, PlatformActorId.New(), "someone@example.test", Origin: origin), CancellationToken.None);

        Assert.Equal(origin, (await clients.FindAsync(id, Tenant, CancellationToken.None))!.Origin);
    }

    [Fact]
    public async Task LinkedClient_WithNoOriginNamed_HasNone()
    {
        var clients = new FakeClientRepository();

        var id = await new ResolveOrCreateLinkedClientHandler(clients).HandleAsync(
            new ResolveOrCreateLinkedClientCommand(Tenant, PlatformActorId.New(), "someone@example.test"), CancellationToken.None);

        Assert.Null((await clients.FindAsync(id, Tenant, CancellationToken.None))!.Origin);
    }

    // Linking a record the host typed in earlier is not a new origin: «вручну» stays «вручну», and a record with
    // none recorded stays without one rather than being tagged «запис» by the booking that linked it.
    [Fact]
    public async Task LinkingAnExistingClient_ChangesNoOrigin()
    {
        var clients = new FakeClientRepository();
        var typedIn = Client.Create(Tenant, "Олена", "Коваль", "typed@example.test", gdprConsentGiven: true, origin: ClientOrigin.Manual);
        var legacy = Client.Create(Tenant, "Ірина", "Шевченко", "legacy@example.test", gdprConsentGiven: true);
        await clients.AddAsync(typedIn, CancellationToken.None);
        await clients.AddAsync(legacy, CancellationToken.None);
        var handler = new ResolveOrCreateLinkedClientHandler(clients);

        await handler.HandleAsync(new ResolveOrCreateLinkedClientCommand(Tenant, PlatformActorId.New(), "typed@example.test"), CancellationToken.None);
        await handler.HandleAsync(new ResolveOrCreateLinkedClientCommand(Tenant, PlatformActorId.New(), "legacy@example.test"), CancellationToken.None);

        Assert.NotNull(typedIn.LinkedActorId);
        Assert.NotNull(legacy.LinkedActorId);
        Assert.Equal(ClientOrigin.Manual, typedIn.Origin);
        Assert.Null(legacy.Origin);
    }
}
