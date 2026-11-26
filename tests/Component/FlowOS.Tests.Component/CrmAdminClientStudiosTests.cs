// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.CRM;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #11449 — «where it goes» in the notification settings has one row per space the person is a client of, and the FIRST row decides whose preferences load. The repository returns the clients in
// no order, so the first space was the database's choice; it is the space's name now, a space with no name last, the ids as the last keys.
public sealed class CrmAdminClientStudiosTests
{
    [Fact]
    public async Task TheStudios_ReadByName_WhateverOrderTheClientsCameIn_ANamelessSpaceLast()
    {
        var actor = Guid.NewGuid();
        var studios = new[] { "Ґама", "Бета", "альфа" }.Select(name => (Id: TenantId.New(), Name: name)).ToList();
        var nameless = TenantId.New();
        var clients = studios.Select(s => s.Id).Prepend(nameless).Select(id => Client.Create(id, "Ніна", "Клієнт", "nina@example.com", gdprConsentGiven: true)).ToList();

        var repository = Substitute.For<IClientRepository>();
        repository.GetByLinkedActorAcrossTenantsAsync(new PlatformActorId(actor), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Client>>(clients));
        var tenants = Substitute.For<ITenantRepository>();
        foreach (var s in studios)
            tenants.FindAsync(s.Id, Arg.Any<CancellationToken>()).Returns(Tenant.Create(s.Id, s.Name, $"slug-{Guid.NewGuid():N}"));
        tenants.FindAsync(nameless, Arg.Any<CancellationToken>()).Returns((Tenant?)null);

        var services = new ServiceCollection().AddSingleton(repository).AddSingleton(tenants);
        var sut = new CrmAdminClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());

        var rows = await sut.GetStudiosWhereActorIsClientAsync(actor, CancellationToken.None);

        Assert.Equal(["альфа", "Бета", "Ґама", string.Empty], rows.Select(r => r.TenantName));
    }
}
