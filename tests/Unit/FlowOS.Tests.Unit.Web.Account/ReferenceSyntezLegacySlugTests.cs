using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Seeding;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #3898 — the reference tenant was seeded as `sintez` and has carried that slug on staging for months.
// Changing the const alone would read, against that database, as "the reference tenant does not exist"
// and provision a second «Синтез» — committed before the host-user creation fails on the taken email,
// leaving a boot that cannot succeed again. These pin the two answers that keeps that from happening:
// an old database is renamed in place, and a database that never had the old slug is left alone (so a
// fresh one still takes the ordinary provisioning path rather than a rename of nothing).
public class ReferenceSyntezLegacySlugTests
{
    [Fact]
    public async Task Adopt_ATenantOnTheOldSlug_RenamesItAndSaves()
    {
        var tenant = Tenant.Create(TenantId.New(), "Синтез", "sintez");
        var repository = new FakeTenantRepository(tenant);

        var adopted = await ReferenceSyntezScenario.AdoptLegacySlugAsync(repository, CancellationToken.None);

        Assert.Same(tenant, adopted);
        Assert.Equal("syntez", tenant.Slug);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task Adopt_ADatabaseWithoutTheOldSlug_ChangesNothing()
    {
        var repository = new FakeTenantRepository(null);

        var adopted = await ReferenceSyntezScenario.AdoptLegacySlugAsync(repository, CancellationToken.None);

        Assert.Null(adopted);
        Assert.Equal(0, repository.SaveCount);
    }

    // The slug is corrected for THIS studio. A tenant someone else created on that name keeps its public
    // address — the seed provisions its own `syntez` instead, as it would on a fresh database.
    [Fact]
    public async Task Adopt_AStrangerOnTheOldSlug_IsLeftAlone()
    {
        var stranger = Tenant.Create(TenantId.New(), "Some Other Studio", "sintez");
        var repository = new FakeTenantRepository(stranger);

        var adopted = await ReferenceSyntezScenario.AdoptLegacySlugAsync(repository, CancellationToken.None);

        Assert.Null(adopted);
        Assert.Equal("sintez", stranger.Slug);
        Assert.Equal(0, repository.SaveCount);
    }

    private sealed class FakeTenantRepository(Tenant? tenant) : ITenantRepository
    {
        public int SaveCount { get; private set; }

        public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken)
            => Task.FromResult(tenant is not null && tenant.Slug == slug ? tenant : null);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCount++;
            return Task.CompletedTask;
        }

        public Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(
            int skip, int take, CancellationToken cancellationToken, string? addressLocality = null)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<Tenant>> ListActiveWithCoordinatesAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task AddAsync(Tenant tenant, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
