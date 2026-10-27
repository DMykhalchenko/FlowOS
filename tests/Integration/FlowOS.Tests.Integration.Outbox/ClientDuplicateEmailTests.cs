// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #8597 (AUD-CRM-005) — against real Postgres: a second client with the same email in a tenant is refused with the documented key,
// not a raw DbUpdateException; the other unique index of the table is not translated; another tenant is not affected.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ClientDuplicateEmailTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public ClientDuplicateEmailTests(OutboxFixture db) => _db = db;

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private async Task<Guid> CreateAsync(TenantId tenant, string email)
    {
        await using var crm = Crm();
        var dto = await new CreateClientHandler(new ClientRepository(crm)).HandleAsync(
            new CreateClientCommand(tenant, "Ana", "Doe", email, null, GdprConsentGiven: true), CancellationToken.None);
        return dto.Id;
    }

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    [Fact]
    public async Task CreatingAClientWithADuplicateEmail_ThrowsCrmClientDuplicate()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var email = NewEmail();
        await CreateAsync(tenant, email);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateAsync(tenant, email));

        Assert.Equal("crm.client_duplicate", ex.Message);
    }

    [Fact]
    public async Task UpdatingAProfileToAnotherClientsEmail_ThrowsCrmClientDuplicate()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var taken = NewEmail();
        await CreateAsync(tenant, taken);
        var other = await CreateAsync(tenant, NewEmail());

        await using var crm = Crm();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new UpdateClientProfileHandler(new ClientRepository(crm)).HandleAsync(
            new UpdateClientProfileCommand(tenant, new ClientId(other), "Ana", "Doe", taken, null), CancellationToken.None));

        Assert.Equal("crm.client_duplicate", ex.Message);
    }

    // CONTROL — the index is per tenant; the same email in another tenant is allowed, so the refusal above is about the tenant and not about the email alone.
    [Fact]
    public async Task Control_SameEmailInAnotherTenant_Succeeds()
    {
        var email = NewEmail();

        await CreateAsync(new TenantId(Guid.NewGuid()), email);
        await CreateAsync(new TenantId(Guid.NewGuid()), email);
    }

    // The OTHER unique index (one client per platform actor in a tenant) is a different invariant and stays untranslated: the caller gets the raw failure, not crm.client_duplicate.
    [Fact]
    public async Task LinkingTwoClientsToOneActor_IsNotTranslatedToCrmClientDuplicate()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var actor = new PlatformActorId(Guid.NewGuid());
        var first = await CreateAsync(tenant, NewEmail());
        var second = await CreateAsync(tenant, NewEmail());

        await using (var crm = Crm())
        {
            var repository = new ClientRepository(crm);
            (await repository.FindAsync(new ClientId(first), tenant, CancellationToken.None))!.Link(actor);
            await repository.SaveChangesAsync(CancellationToken.None);
        }

        await using var again = Crm();
        var repo = new ClientRepository(again);
        (await repo.FindAsync(new ClientId(second), tenant, CancellationToken.None))!.Link(actor);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => repo.SaveChangesAsync(CancellationToken.None));
        Assert.DoesNotContain("crm.client_duplicate", ex.Message);
    }
}
