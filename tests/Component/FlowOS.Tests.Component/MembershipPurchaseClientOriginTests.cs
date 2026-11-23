using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #7487 (DEC-277 D27-S1) — «абонемент»: a person who bought a membership before ever booking reaches the studio's list tagged with that source. The handler records whatever origin it is
// given (ClientOriginHandlerTests); this is the call site that has to NAME it, run through the real MembershipPurchaseClient and the real handler over a recording repository.
public sealed class MembershipPurchaseClientOriginTests
{
    [Fact]
    public async Task APersonWhoBoughtAMembershipFirst_IsANewClientTaggedMembership()
    {
        var tenant = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var asked = new List<ClientOrigin>();

        var lookup = Substitute.For<ILinkedClientCommandLookup>();
        lookup.ForAsync(Arg.Any<TenantId>(), Arg.Any<PlatformActorId>(), Arg.Any<ClientOrigin>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                asked.Add(call.ArgAt<ClientOrigin>(2));
                return Task.FromResult(new ResolveOrCreateLinkedClientCommand(call.ArgAt<TenantId>(0), call.ArgAt<PlatformActorId>(1), "buyer@example.com", "Покупець", Origin: call.ArgAt<ClientOrigin>(2)));
            });

        Client? created = null;
        var clients = Substitute.For<IClientRepository>();
        clients.AddAsync(Arg.Do<Client>(c => created = c), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var services = new ServiceCollection();
        services.AddScoped(_ => lookup);
        services.AddScoped(_ => new ResolveOrCreateLinkedClientHandler(clients));
        await using var provider = services.BuildServiceProvider();

        var client = new MembershipPurchaseClient(provider.GetRequiredService<IServiceScopeFactory>());

        await client.ResolveClientIdAsync(tenant, actor, "buyer@example.com", CancellationToken.None);

        Assert.Equal([ClientOrigin.Membership], asked);
        Assert.NotNull(created);
        Assert.Equal(ClientOrigin.Membership, created.Origin);
    }
}
