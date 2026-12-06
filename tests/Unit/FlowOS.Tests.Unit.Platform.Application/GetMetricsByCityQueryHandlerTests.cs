using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #7581 L2 — the handler joins the active studios, their Pro and the week's bookings per tenant, then folds by city.
public sealed class GetMetricsByCityQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly City Kyiv = new("kyiv", "Київ", "у Києві", ["Kyiv"]);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Cities : ICityReference
    {
        public IReadOnlyList<City> All { get; } = [Kyiv];
        public bool TryGetBySlug(string slug, out City city) { city = Kyiv; return slug == "kyiv"; }
        public bool TryResolveLocality(string? locality, out City city) { city = Kyiv; return locality == "Київ"; }
    }

    private static IPlatformAdminStudioRepository Studios(params ActiveStudioLocality[] rows)
    {
        var studios = Substitute.For<IPlatformAdminStudioRepository>();
        studios.ListActiveLocalitiesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ActiveStudioLocality>>(rows));
        return studios;
    }

    private static ISubscriptionRepository Subscriptions(params Subscription[] rows)
    {
        var repository = Substitute.For<ISubscriptionRepository>();
        repository.ListForStudiosAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Subscription>>(rows));
        return repository;
    }

    [Fact]
    public async Task JoinsBookingsAndPro_ByTenant_AndFoldsByCity()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        var pro = Subscription.StartTrial(
            SubscriptionSubject.Studio(new TenantId(a)), SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));
        var handler = new GetMetricsByCityQueryHandler(
            Studios(new(a, "Київ"), new(b, "Київ"), new(c, "Київ")), Subscriptions(pro), new Cities(), new FixedClock());

        var rows = await handler.HandleAsync(
            new GetMetricsByCityQuery(new Dictionary<Guid, long> { [a] = 5, [b] = 2, [Guid.NewGuid()] = 99 }), CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal(3, row.Spaces);
        Assert.Equal(7, row.Bookings);
        Assert.Equal(1, row.ProSpaces);
    }

    [Fact]
    public async Task AStudioWithNoBookingEntry_CountsZero_AndOtherCitiesNeedThreeSpaces()
    {
        var handler = new GetMetricsByCityQueryHandler(
            Studios(new(Guid.NewGuid(), "Київ"), new(Guid.NewGuid(), null), new(Guid.NewGuid(), "село")), Subscriptions(), new Cities(), new FixedClock());

        var rows = await handler.HandleAsync(new GetMetricsByCityQuery(new Dictionary<Guid, long>()), CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.True(row.IsOtherCities);
        Assert.Equal(3, row.Spaces);
        Assert.Equal(0, row.Bookings);
    }

    [Fact]
    public async Task TwoSpacesOutsideAnyNamedCity_GiveNoRow()
    {
        var handler = new GetMetricsByCityQueryHandler(
            Studios(new(Guid.NewGuid(), "Київ"), new(Guid.NewGuid(), null)), Subscriptions(), new Cities(), new FixedClock());

        var rows = await handler.HandleAsync(new GetMetricsByCityQuery(new Dictionary<Guid, long>()), CancellationToken.None);

        Assert.Empty(rows);
    }
}
