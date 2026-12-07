// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// #12320 layer 8 (boards HallDemandPublic, DeskHallDemandPublic): the public «Шукають зал» reads the open requests of every catalogue city and carries NOTHING that names a teacher.
public sealed class PublicHallDemandClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private static readonly ICityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] }, { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }
        """);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static HallSeekRequest Request(PlatformActorId teacher, string city, string? district = null) => HallSeekRequest.Publish(
        teacher, new HallSeekWhen(HallSeekDays.Tuesday | HallSeekDays.Thursday, HallSeekPartsOfDay.None, new TimeOnly(19, 0)), new HallSeekPlace(city, district),
        HallSeekDuration.OneAndHalfHours, HallSeekArrangement.Regular, 40_000, 12, ["safety.shelter"], null, Now.AddHours(-2));

    private static ServiceProvider Provider(bool flagOn, IReadOnlyList<HallSeekRequest> open, params PlatformActorId[] hidden)
    {
        var repository = Substitute.For<IHallSeekRepository>();
        repository.ListOpenInCitiesAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call => open.Where(r => call.Arg<IReadOnlyCollection<string>>().Contains(r.CitySlug)).ToList());
        var gate = Substitute.For<IReleaseFlagGate>();
        gate.IsEnabled(ReleaseFlags.LeasingSeekHall).Returns(flagOn);
        var hiding = Substitute.For<IPractitionerHiddenActors>();
        hiding.GetAsync(HidingLevels.Everywhere, Arg.Any<CancellationToken>()).Returns(new HiddenActorSet(true, hidden));

        return new ServiceCollection()
            .AddSingleton(repository)
            .AddSingleton(gate)
            .AddSingleton(hiding)
            .AddSingleton(Cities)
            .AddSingleton<TimeProvider>(new FixedClock(Now))
            .AddScoped<ListOpenHallSeekRequestsInCitiesHandler>()
            .BuildServiceProvider();
    }

    private static PublicHallDemandClient Client(ServiceProvider provider) => new(provider.GetRequiredService<IServiceScopeFactory>());

    [Fact]
    public async Task TheRead_ListsTheOpenRequestsOfEveryCity_WithNoTeacher()
    {
        using var provider = Provider(true, [Request(PlatformActorId.New(), "kyiv", "podil"), Request(PlatformActorId.New(), "lviv")]);

        var cards = await Client(provider).GetAsync(CancellationToken.None);

        Assert.Equal(2, cards.Count);
        var kyiv = Assert.Single(cards, c => c.CitySlug == "kyiv");
        Assert.Equal("podil", kyiv.DistrictSlug);
        Assert.Equal(HallSeekDuration.OneAndHalfHours, kyiv.Duration);
        Assert.Equal(40_000, kyiv.MaxHourPriceKopecks);
        Assert.Equal(12, kyiv.People);
        Assert.Equal(["safety.shelter"], kyiv.Needs);
        Assert.DoesNotContain(typeof(PublicHallDemandCard).GetProperties(), p => p.PropertyType == typeof(PlatformActorId) || p.PropertyType == typeof(Guid));
    }

    [Fact]
    public async Task TheRead_LeavesOutARequestOfAHiddenTeacher()
    {
        var hidden = PlatformActorId.New();
        using var provider = Provider(true, [Request(hidden, "kyiv"), Request(PlatformActorId.New(), "kyiv")], hidden);

        var cards = await Client(provider).GetAsync(CancellationToken.None);

        Assert.Single(cards);
    }

    [Fact]
    public async Task TheRead_IsEmpty_WhileTheFlagIsOff()
    {
        using var provider = Provider(false, [Request(PlatformActorId.New(), "kyiv")]);

        Assert.Empty(await Client(provider).GetAsync(CancellationToken.None));
    }
}
