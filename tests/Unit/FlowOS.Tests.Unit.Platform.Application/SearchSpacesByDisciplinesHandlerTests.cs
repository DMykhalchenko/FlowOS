// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Places;
using FlowOS.Modules.Platform.Domain.Tenants;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #11449 — «Знайти простір»: the places come back in no order (the repository loads every place and filters in memory), and the page only moves the recommended space first, so the rest
// read in the order the database happened to return. The handler is where the space's NAME is known, so it sorts there: by name, the tenant id last, a space with no match is absent.
public sealed class SearchSpacesByDisciplinesHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task TheSpaces_ReadByName_WhateverOrderThePlacesCameIn_AndATenantThatCannotBeReadIsSkipped()
    {
        var tenants = new FakeTenantRepository();
        var places = new List<PlaceCharacteristics>();
        foreach (var name in new[] { "Ґама", "Бета", "альфа", "Бета" })
        {
            var id = TenantId.New();
            var tenant = Tenant.Create(id, name, $"slug-{Guid.NewGuid():N}");
            if (name == "альфа")
                tenant.SetLogo("logo.abc");
            tenants.Add(tenant);
            places.Add(WelcomingYoga(id));
        }

        places.Insert(1, WelcomingYoga(TenantId.New()));
        var repository = Substitute.For<IPlaceCharacteristicsRepository>();
        repository.SearchByDisciplinesAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PlaceCharacteristics>>(places));

        var result = await new SearchSpacesByDisciplinesHandler(repository, tenants)
            .HandleAsync(new SearchSpacesByDisciplinesQuery(["Yoga"]), CancellationToken.None);

        Assert.Equal(["альфа", "Бета", "Бета", "Ґама"], result.Select(r => r.TenantName));
        Assert.Equal(["logo.abc", null, null, null], result.Select(r => r.LogoRef));
        var twins = result.Where(r => r.TenantName == "Бета").Select(r => r.TenantId).ToList();
        Assert.Equal(twins.Order(), twins);
    }

    private static PlaceCharacteristics WelcomingYoga(TenantId tenant)
    {
        var place = PlaceCharacteristics.Create(tenant);
        place.SetDisciplinesWelcomed(["Yoga"], "test", Now);
        return place;
    }
}
