// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

// DEC-133 (#5894) — a phone-keyed account (DEC-116 (ruling 3 is DEC-117's)) has no email, and books anyway.
public sealed class ResolveOrCreateLinkedClientHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task NoEmail_CreatesAClientWithThePhone()
    {
        var clients = new FakeClientRepository();
        var actor = PlatformActorId.New();

        var id = await new ResolveOrCreateLinkedClientHandler(clients).HandleAsync(
            new ResolveOrCreateLinkedClientCommand(Tenant, actor, Email: null, "Олена Коваль", "+380501234567"),
            CancellationToken.None);

        var client = await clients.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal(actor, client!.LinkedActorId);
        Assert.Null(client.Email);
        Assert.Equal("+380501234567", client.Phone);
    }

    // Two phone-only people in one studio. A lookup by a null email would match the FIRST one's client (EF
    // translates `Email == null` to IS NULL) and then refuse to link it to the second person — so the second
    // phone-keyed booker in any studio would be refused for good.
    [Fact]
    public async Task NoEmail_TwoPeople_EachGetTheirOwnClient()
    {
        var clients = new FakeClientRepository();
        var handler = new ResolveOrCreateLinkedClientHandler(clients);

        var first = await handler.HandleAsync(
            new ResolveOrCreateLinkedClientCommand(Tenant, PlatformActorId.New(), Email: null, Phone: "+380501234567"),
            CancellationToken.None);
        var second = await handler.HandleAsync(
            new ResolveOrCreateLinkedClientCommand(Tenant, PlatformActorId.New(), Email: null, Phone: "+380671234567"),
            CancellationToken.None);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task NoEmail_RepeatBooking_ReturnsTheSameClient()
    {
        var clients = new FakeClientRepository();
        var handler = new ResolveOrCreateLinkedClientHandler(clients);
        var command = new ResolveOrCreateLinkedClientCommand(Tenant, PlatformActorId.New(), Email: null, Phone: "+380501234567");

        var first = await handler.HandleAsync(command, CancellationToken.None);
        var again = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(first, again);
    }

    // #8596, INV-CRM-004 — step 2 binds a pre-existing record found by email; a blocked one is no longer bound.
    [Fact]
    public async Task ExistingBlockedClientWithSameEmail_IsNotBound()
    {
        var clients = new FakeClientRepository();
        var blocked = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        blocked.Block();
        await clients.AddAsync(blocked, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ResolveOrCreateLinkedClientHandler(clients).HandleAsync(
                new ResolveOrCreateLinkedClientCommand(Tenant, PlatformActorId.New(), "ana@example.com", "Ana Doe"),
                CancellationToken.None));

        Assert.Equal("crm.client_blocked", ex.Message);
        Assert.Null(blocked.LinkedActorId);
    }

    // #11044 — a person who booked first with no phone and added a confirmed one in the account since: the next booking puts it on the record.
    [Fact]
    public async Task RepeatBooking_AfterTheAccountGotAPhone_PutsItOnTheRecord()
    {
        var clients = new FakeClientRepository();
        var handler = new ResolveOrCreateLinkedClientHandler(clients);
        var actor = PlatformActorId.New();

        var id = await handler.HandleAsync(
            new ResolveOrCreateLinkedClientCommand(Tenant, actor, "olena@example.com", "Олена Коваль"), CancellationToken.None);
        Assert.Null((await clients.FindAsync(id, Tenant, CancellationToken.None))!.Phone);

        await handler.HandleAsync(
            new ResolveOrCreateLinkedClientCommand(Tenant, actor, "olena@example.com", "Олена Коваль", "+380501234567"), CancellationToken.None);

        var client = await clients.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal("+380501234567", client!.Phone);
        Assert.True(client.PhoneFromAccount);
    }

    [Fact]
    public async Task RepeatBooking_AfterTheAccountChangedItsPhone_FollowsTheAccount()
    {
        var clients = new FakeClientRepository();
        var handler = new ResolveOrCreateLinkedClientHandler(clients);
        var actor = PlatformActorId.New();
        var id = await handler.HandleAsync(
            new ResolveOrCreateLinkedClientCommand(Tenant, actor, "olena@example.com", "Олена Коваль", "+380501234567"), CancellationToken.None);

        await handler.HandleAsync(
            new ResolveOrCreateLinkedClientCommand(Tenant, actor, "olena@example.com", "Олена Коваль", "+380671234567"), CancellationToken.None);

        Assert.Equal("+380671234567", (await clients.FindAsync(id, Tenant, CancellationToken.None))!.Phone);
    }

    [Fact]
    public async Task RepeatBooking_NeverOverwritesANumberTheSpaceTyped()
    {
        var clients = new FakeClientRepository();
        var handler = new ResolveOrCreateLinkedClientHandler(clients);
        var actor = PlatformActorId.New();
        var id = await handler.HandleAsync(
            new ResolveOrCreateLinkedClientCommand(Tenant, actor, "olena@example.com", "Олена Коваль", "+380501234567"), CancellationToken.None);
        var typed = await clients.FindAsync(id, Tenant, CancellationToken.None);
        typed!.UpdateProfile("Олена", "Коваль", "olena@example.com", "+380931112233");

        await handler.HandleAsync(
            new ResolveOrCreateLinkedClientCommand(Tenant, actor, "olena@example.com", "Олена Коваль", "+380671234567"), CancellationToken.None);

        Assert.Equal("+380931112233", typed.Phone);
    }

    // DEC-133 — the caller hands in the CONFIRMED account phone only; with none handed in, the record is left as it is.
    [Fact]
    public async Task RepeatBooking_WithNoConfirmedPhone_ChangesNothing()
    {
        var clients = new FakeClientRepository();
        var handler = new ResolveOrCreateLinkedClientHandler(clients);
        var actor = PlatformActorId.New();
        var id = await handler.HandleAsync(
            new ResolveOrCreateLinkedClientCommand(Tenant, actor, "olena@example.com", "Олена Коваль"), CancellationToken.None);

        await handler.HandleAsync(
            new ResolveOrCreateLinkedClientCommand(Tenant, actor, "olena@example.com", "Олена Коваль", Phone: null), CancellationToken.None);

        Assert.Null((await clients.FindAsync(id, Tenant, CancellationToken.None))!.Phone);
    }
}
