// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #11449 against a real database, one tenant per test in the shared database: the halls of a space and the default list of the client picker read in an order of their own.
// The halls were `OrderBy(Name)` with nothing after it, and the first hall is the studio's default space in the wizards; the picker's untyped list is the first 10 clients by last name,
// first name, id — `AttendanceAdminClient`'s walk-in search pages over that same order. One save per row, the highest id first: the provider sorts the inserts of one SaveChanges by key, so a batch
// would land in id order and hide a missing tie-break.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ListOrderRepositoryTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public ListOrderRepositoryTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Scheduling() => new(new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task HallsOfASpace_ReadByName_TheIdBreaksATie()
    {
        var tenant = TenantId.New();
        var halls = new[] { "Яхонт", "Бета", "Бета", "Альфа", "Бета", "Бета" }.Select(n => Hall.Create(tenant, n, 10)).OrderByDescending(h => h.Id.Value.ToString(), StringComparer.Ordinal).ToList();
        foreach (var hall in halls)
        {
            await using var write = Scheduling();
            write.Halls.Add(hall);
            await write.SaveChangesAsync();
        }

        await using var db = Scheduling();
        var found = await new HallRepository(db).GetByTenantAsync(tenant, CancellationToken.None);
        var twinsByTheDatabase = await db.Halls.Where(h => h.TenantId == tenant && h.Name == "Бета").OrderBy(h => h.Id).Select(h => h.Id).ToListAsync();

        Assert.Equal(["Альфа", "Бета", "Бета", "Бета", "Бета", "Яхонт"], found.Select(h => h.Name));
        Assert.Equal(twinsByTheDatabase, found.Where(h => h.Name == "Бета").Select(h => h.Id));
    }

    [Fact]
    public async Task ClientsOfASpace_ReadByLastName_ThenFirstName_TheIdBreaksATie_AndPagesDoNotOverlap()
    {
        var tenant = TenantId.New();
        var people = new[] { ("Олена", "Яр"), ("Анна", "Бондар"), ("Олена", "Бондар"), ("Анна", "Бондар"), ("Анна", "Бондар"), ("Анна", "Бондар") }
            .Select((p, i) => Client.Create(tenant, p.Item1, p.Item2, $"c{i}-{Guid.NewGuid():N}@example.com", gdprConsentGiven: true))
            .OrderByDescending(c => c.Id.Value.ToString(), StringComparer.Ordinal)
            .ToList();
        foreach (var client in people)
        {
            await using var write = Crm();
            write.Clients.Add(client);
            await write.SaveChangesAsync();
        }

        await using var crm = Crm();
        var repository = new ClientRepository(crm);
        var all = await repository.SearchAsync(tenant, null, 0, 100, CancellationToken.None);
        var firstPage = await repository.SearchAsync(tenant, null, 0, 3, CancellationToken.None);
        var secondPage = await repository.SearchAsync(tenant, null, 3, 3, CancellationToken.None);
        var twinsByTheDatabase = await crm.Clients.Where(c => c.TenantId == tenant && c.FirstName == "Анна" && c.LastName == "Бондар").OrderBy(c => c.Id).Select(c => c.Id).ToListAsync();

        Assert.Equal(["Анна Бондар", "Анна Бондар", "Анна Бондар", "Анна Бондар", "Олена Бондар", "Олена Яр"], all.Select(c => $"{c.FirstName} {c.LastName}"));
        Assert.Equal(twinsByTheDatabase, all.Where(c => c.FirstName == "Анна" && c.LastName == "Бондар").Select(c => c.Id));
        Assert.Equal(all.Select(c => c.Id), [.. firstPage.Select(c => c.Id), .. secondPage.Select(c => c.Id)]);
    }
}
