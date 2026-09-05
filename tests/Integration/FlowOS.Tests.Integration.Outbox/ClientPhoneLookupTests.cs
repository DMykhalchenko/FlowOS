// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #5119 — the defect was a QUERY, so the fix is not proven by a value-object test. `PhoneMatchForms` is
// unit-tested on its own; what only a real database answers is whether EF translates the widened match
// at all, and whether it finds a row written in a shape nothing ever backfilled.
//
// The row this reproduces is not hypothetical: measured on staging 2026-09-05, `crm.clients` holds 14
// rows, 13 with a null phone and exactly one non-null — 10 characters, no leading '+'. That single row
// is the whole live population of this defect, and it is in precisely the shape an exact-match lookup
// against a Telegram contact share can never find.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ClientPhoneLookupTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public ClientPhoneLookupTests(OutboxFixture db) => _db = db;

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static Client AClientWithPhone(TenantId tenant, string phone) =>
        Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com",
            gdprConsentGiven: true, phone: phone);

    // Every stored shape, looked up by the form a Telegram contact share actually arrives in since
    // #5149 put the '+' on at the ingress. The national row is THE staging row's shape.
    [Theory]
    [InlineData("0671234567")]
    [InlineData("380671234567")]
    [InlineData("+380671234567")]
    public async Task AClientStoredInAnyEquivalentShape_IsFoundByTheInternationalForm(string storedAs)
    {
        var tenant = new TenantId(Guid.NewGuid());

        await using (var crm = Crm())
        {
            crm.Clients.Add(AClientWithPhone(tenant, storedAs));
            await crm.SaveChangesAsync();
        }

        await using (var crm = Crm())
        {
            var found = await new ClientRepository(crm)
                .FindByPhoneAsync(tenant, "+380671234567", CancellationToken.None);

            Assert.Single(found);
        }
    }

    // THE CONTROL. Widening a match is only safe if it did not become a match-anything: a different
    // number in the same tenant must still return nothing. Without this, the theory above passes for a
    // query that dropped its phone predicate altogether.
    [Fact]
    public async Task ADifferentNumber_IsStillNotFound()
    {
        var tenant = new TenantId(Guid.NewGuid());

        await using (var crm = Crm())
        {
            crm.Clients.Add(AClientWithPhone(tenant, "0501234567"));
            await crm.SaveChangesAsync();
        }

        await using (var crm = Crm())
        {
            var found = await new ClientRepository(crm)
                .FindByPhoneAsync(tenant, "+380671234567", CancellationToken.None);

            Assert.Empty(found);
        }
    }

    // Tenant isolation is not weakened by matching more shapes — the same number under another tenant
    // stays invisible. A lookup that widens on one axis is exactly where a second axis quietly opens.
    [Fact]
    public async Task AnotherTenantsClient_WithTheSameNumber_IsNotFound()
    {
        var mine = new TenantId(Guid.NewGuid());
        var theirs = new TenantId(Guid.NewGuid());

        await using (var crm = Crm())
        {
            crm.Clients.Add(AClientWithPhone(theirs, "0671234567"));
            await crm.SaveChangesAsync();
        }

        await using (var crm = Crm())
        {
            var found = await new ClientRepository(crm)
                .FindByPhoneAsync(mine, "+380671234567", CancellationToken.None);

            Assert.Empty(found);
        }
    }
}
