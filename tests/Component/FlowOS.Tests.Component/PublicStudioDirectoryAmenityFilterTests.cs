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

// #7666 / D48-A7 — the amenity filter of the spaces feed, against the real PublicStudioDirectoryClient.
// The property under test is ORDER: the filter must run before the visitor's window is cut. Applied after,
// a place that matches but sits past the first `take` candidates reads as «none».
public sealed class PublicStudioDirectoryAmenityFilterTests
{
    private static Tenant Studio(string name) => Tenant.Create(TenantId.New(), name, name.ToLowerInvariant());

    private static PublicStudioDirectoryClient Client(IReadOnlyList<Tenant> tenants, params Tenant[] withAmenities)
    {
        var tenantRepo = Substitute.For<ITenantRepository>();
        // The real repository honours skip/take; the double must too, or the test would prove nothing about windows.
        tenantRepo.ListActiveAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>(), Arg.Any<string?>())
            .Returns(call =>
            {
                var skip = (int)call[0];
                var take = (int)call[1];
                return Task.FromResult<(IReadOnlyList<Tenant>, int)>(
                    (tenants.Skip(skip).Take(take).ToList(), tenants.Count));
            });

        var allIds = (IReadOnlySet<TenantId>)tenants.Select(t => t.Id).ToHashSet();
        var pages = Substitute.For<IContentPageRepository>();
        pages.ListTenantIdsWithPublishedPageAsync(Arg.Any<IReadOnlyCollection<TenantId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(allIds));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.ListTenantIdsWithBookingOpenSlotAsync(
                Arg.Any<IReadOnlyCollection<TenantId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult((IReadOnlySet<TenantId>)new HashSet<TenantId>()));

        var places = Substitute.For<IPlaceCharacteristicsRepository>();
        places.SearchTenantsByAmenitiesAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<TenantId>>(withAmenities.Select(t => t.Id).ToList()));

        var services = new ServiceCollection();
        services.AddScoped(_ => tenantRepo);
        services.AddScoped(_ => pages);
        services.AddScoped(_ => slots);
        services.AddScoped(_ => places);
        services.AddScoped<FlowOS.Modules.Platform.Application.Tenants.IWithheldTenants>(_ => new NoWithheldTenants());
        var halls = Substitute.For<IHallRepository>();
        halls.GetByTenantAsync(Arg.Any<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<FlowOS.Modules.Scheduling.Domain.Entities.Hall>>([]));
        services.AddScoped(_ => halls);
        services.AddScoped<GetHallsHandler>();
        return new PublicStudioDirectoryClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    [Fact]
    public async Task AMatchPastTheFirstWindow_IsStillFound_NotReportedAsNone()
    {
        // Twelve studios by name; only the LAST one has the amenity. A window of 5 would never see it.
        var tenants = Enumerable.Range(1, 12).Select(i => Studio($"Studio {i:00}")).ToList();
        var client = Client(tenants, tenants[^1]);

        var (items, hasMore) = await client.GetListableStudiosAsync(
            take: 5, CancellationToken.None, amenityKeys: ["power.generator"]);

        Assert.Equal("Studio 12", Assert.Single(items).Name);
        Assert.False(hasMore);
    }

    [Fact]
    public async Task WithoutKeys_TheWindowIsCutAsBefore_WithTheControlThatTheFilterIsWhatChangedIt()
    {
        var tenants = Enumerable.Range(1, 12).Select(i => Studio($"Studio {i:00}")).ToList();
        var client = Client(tenants, tenants[^1]);

        var (items, hasMore) = await client.GetListableStudiosAsync(take: 5, CancellationToken.None);

        Assert.Equal(5, items.Count);
        Assert.True(hasMore);
        Assert.DoesNotContain(items, i => i.Name == "Studio 12");
    }

    [Fact]
    public async Task MoreMatchesThanTheWindow_CutsTheWindow_AndSaysThereIsMore()
    {
        var tenants = Enumerable.Range(1, 12).Select(i => Studio($"Studio {i:00}")).ToList();
        var client = Client(tenants, tenants.Skip(4).ToArray());

        var (items, hasMore) = await client.GetListableStudiosAsync(
            take: 3, CancellationToken.None, amenityKeys: ["power.generator"]);

        Assert.Equal(3, items.Count);
        Assert.True(hasMore);
    }

    [Fact]
    public async Task NoPlaceHasEveryKey_IsAnHonestEmpty()
    {
        var tenants = Enumerable.Range(1, 4).Select(i => Studio($"Studio {i:00}")).ToList();
        var client = Client(tenants);

        var (items, hasMore) = await client.GetListableStudiosAsync(
            take: 5, CancellationToken.None, amenityKeys: ["power.generator", "comfort.shower"]);

        Assert.Empty(items);
        Assert.False(hasMore);
    }
    // #10222 / DEC-401 — the listability rule now asks the platform which studios are withheld; none is, here.
    private sealed class NoWithheldTenants : FlowOS.Modules.Platform.Application.Tenants.IWithheldTenants
    {
        public Task<IReadOnlySet<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>> WithheldAmongAsync(
            IReadOnlyCollection<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId> candidateIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>>(new HashSet<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>());

        public Task<bool> IsWithheldAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<bool> IsReviewAccountOfAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }
}
