// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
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
}
