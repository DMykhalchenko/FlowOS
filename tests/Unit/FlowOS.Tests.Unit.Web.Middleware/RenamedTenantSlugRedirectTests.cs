using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Middleware;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #3898 — the reference studio's slug was corrected from `sintez` to `syntez`, and the old address is
// the one printed in its Instagram/Facebook bios, so it moves (301) instead of breaking (404).
//
// The decision is tested here rather than only through the live server because its two hard cases cannot
// both exist in one seeded database: the redirect must fire when NOBODY holds the old slug and must NOT
// fire while somebody does. `PublicSurfaceExistenceMiddlewareTests` proves the status line and the header
// over real HTTP; these pin when the redirect is owed at all.
public class RenamedTenantSlugRedirectTests
{
    [Theory]
    [InlineData("/s/sintez", "/s/syntez")]
    [InlineData("/s/sintez/classes", "/s/syntez/classes")]
    [InlineData("/pages/sintez/pro-prostir", "/pages/syntez/pro-prostir")]
    // Not one of the routes the middleware's own existence check governs — and the one that carries
    // money: the payment providers' return URL is persisted with the slug in it, so a checkout begun
    // before the rename comes back to the old address after it.
    [InlineData("/s/sintez/book/6f9619ff-8b86-d011-b42d-00cf4fc964ff", "/s/syntez/book/6f9619ff-8b86-d011-b42d-00cf4fc964ff")]
    public async Task ASlugNobodyHolds_MovesToTheCurrentOne(string requested, string expected)
    {
        var target = await PublicSurfaceExistenceMiddleware.RenamedSlugTargetAsync(
            requested, new FakeTenantRepository(null), CancellationToken.None);

        Assert.Equal(expected, target);
    }

    // Slugs are persisted lower-cased and the repository compares exactly, so an upper-case request must
    // be normalised before the lookup — otherwise it reads as "nobody holds this" and redirects away from
    // a tenant that does.
    [Fact]
    public async Task AnUpperCaseRequest_IsNormalisedBeforeItIsAnswered()
    {
        var free = await PublicSurfaceExistenceMiddleware.RenamedSlugTargetAsync(
            "/s/SINTEZ", new FakeTenantRepository(null), CancellationToken.None);

        var held = await PublicSurfaceExistenceMiddleware.RenamedSlugTargetAsync(
            "/s/SINTEZ", new FakeTenantRepository(Tenant.Create(TenantId.New(), "Синтез", "sintez")), CancellationToken.None);

        Assert.Equal("/s/syntez", free);
        Assert.Null(held);
    }

    // A permanent redirect is cached indefinitely, so it may only ever answer for an address nobody
    // holds. While a tenant still answers on the old slug — the rename not yet applied, or another studio
    // having taken the name — its own states (suspended, unpublished page, unknown page) stay its own.
    [Fact]
    public async Task ASlugSomebodyStillHolds_IsLeftToItsOwner()
    {
        var repository = new FakeTenantRepository(Tenant.Create(TenantId.New(), "Синтез", "sintez"));

        Assert.Null(await PublicSurfaceExistenceMiddleware.RenamedSlugTargetAsync("/s/sintez", repository, CancellationToken.None));
        Assert.Null(await PublicSurfaceExistenceMiddleware.RenamedSlugTargetAsync("/pages/sintez/no-such-page", repository, CancellationToken.None));
    }

    [Theory]
    [InlineData("/s/real-studio")]
    [InlineData("/s/no-such-studio/classes")]
    [InlineData("/p/sintez")]
    [InlineData("/")]
    public async Task ASlugNobodyRenamed_IsNotRedirectedAtAll(string requested)
    {
        var target = await PublicSurfaceExistenceMiddleware.RenamedSlugTargetAsync(
            requested, new FakeTenantRepository(null), CancellationToken.None);

        Assert.Null(target);
    }

    // `Request.Path` arrives percent-DECODED. Written into the Location header as-is, a Cyrillic page
    // slug (or an encoded CRLF) is a header value Kestrel refuses — a 500 where a 404 used to be.
    [Fact]
    public async Task TheTargetIsReEncoded_NotHandedBackDecoded()
    {
        var target = await PublicSurfaceExistenceMiddleware.RenamedSlugTargetAsync(
            "/pages/sintez/про-нас", new FakeTenantRepository(null), CancellationToken.None);

        Assert.Equal("/pages/syntez/%D0%BF%D1%80%D0%BE-%D0%BD%D0%B0%D1%81", target);
    }

    private sealed class FakeTenantRepository(Tenant? tenant) : ITenantRepository
    {
        public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken)
            => Task.FromResult(tenant is not null && tenant.Slug == slug ? tenant : null);

        public Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(
            int skip, int take, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task AddAsync(Tenant tenant, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
