// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10222 / DEC-401 — a review account's studio is kept out of EVERY public list by one filter inside the listability
// rule: the directory, the sitemap's set and the places all read through it. Each list is asserted against the real
// PublicStudioDirectoryClient, with the same studios once withheld and once not, so a filter that dropped everything
// (or nothing) would fail one of the two.
public sealed class WithheldStudioListingTests
{
    private static Tenant Studio(string name) => Tenant.Create(TenantId.New(), name, name.ToLowerInvariant());

    private sealed class Withholding(IReadOnlySet<TenantId> ids) : IWithheldTenants
    {
        public Task<IReadOnlySet<TenantId>> WithheldAmongAsync(IReadOnlyCollection<TenantId> candidateIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<TenantId>>(candidateIds.Where(ids.Contains).ToHashSet());

        public Task<bool> IsWithheldAsync(TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult(ids.Contains(tenantId));
        public Task<bool> IsReviewAccountOfAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private static PublicStudioDirectoryClient Client(IReadOnlyList<Tenant> tenants, params Tenant[] withheld)
    {
        var tenantRepo = Substitute.For<ITenantRepository>();
        tenantRepo.ListActiveAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>(), Arg.Any<string?>())
            .Returns(call => Task.FromResult<(IReadOnlyList<Tenant>, int)>(
                (tenants.Skip((int)call[0]).Take((int)call[1]).ToList(), tenants.Count)));

        // Every studio is otherwise listable (a published page), so the ONLY thing that can remove one is the withholding.
        var pages = Substitute.For<IContentPageRepository>();
        pages.ListTenantIdsWithPublishedPageAsync(Arg.Any<IReadOnlyCollection<TenantId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult((IReadOnlySet<TenantId>)tenants.Select(t => t.Id).ToHashSet()));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.ListTenantIdsWithBookingOpenSlotAsync(
                Arg.Any<IReadOnlyCollection<TenantId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult((IReadOnlySet<TenantId>)new HashSet<TenantId>()));

        var services = new ServiceCollection();
        services.AddScoped(_ => tenantRepo);
        services.AddScoped(_ => pages);
        services.AddScoped(_ => slots);
        services.AddScoped(_ => Substitute.For<IPlaceCharacteristicsRepository>());
        services.AddScoped<IWithheldTenants>(_ => new Withholding(withheld.Select(t => t.Id).ToHashSet()));
        var halls = Substitute.For<IHallRepository>();
        halls.GetByTenantAsync(Arg.Any<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<FlowOS.Modules.Scheduling.Domain.Entities.Hall>>([]));
        services.AddScoped(_ => halls);
        services.AddScoped<GetHallsHandler>();
        return new PublicStudioDirectoryClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    [Fact]
    public async Task TheDirectory_DropsAWithheldStudio_AndKeepsTheOthers()
    {
        var ordinary = Studio("Ordinary");
        var review = Studio("Review");
        var client = Client([ordinary, review], withheld: review);

        var (items, _) = await client.GetListableStudiosAsync(take: 10, CancellationToken.None);

        Assert.Equal("Ordinary", Assert.Single(items).Name);
    }

    [Fact]
    public async Task TheDirectory_ListsBothWhenNothingIsWithheld_TheControl()
    {
        var client = Client([Studio("Ordinary"), Studio("Review")]);

        var (items, _) = await client.GetListableStudiosAsync(take: 10, CancellationToken.None);

        Assert.Equal(2, items.Count);
    }

    [Fact]
    public async Task TheSitemapSet_DropsAWithheldStudio_AndKeepsTheOthers()
    {
        var ordinary = Studio("Ordinary");
        var review = Studio("Review");
        var client = Client([ordinary, review], withheld: review);

        var studios = await client.GetAllListableStudiosAsync(CancellationToken.None);

        Assert.Equal(ordinary.Id, Assert.Single(studios).TenantId);
    }

    [Fact]
    public async Task ThePlaces_DropAWithheldStudio_AndKeepTheOthers()
    {
        var ordinary = Studio("Ordinary");
        var review = Studio("Review");
        var client = Client([ordinary, review], withheld: review);

        var places = await client.GetAllListablePlacesAsync(CancellationToken.None);

        Assert.Equal("Ordinary", Assert.Single(places).Name);
    }
}
