// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Leasing;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// #7361 / owner ruling 2026-10-18 (кто что видит): «Знайти зал» reads across studios, so what a hall may carry out of its studio is pinned by
// its SHAPE. The list is exact on purpose — a new field fails here and has to be argued as a privacy question, not slipped in with a feature.
public sealed class FoundHallPrivacyTests
{
    private static readonly string[] Published =
    [
        nameof(FoundHall.LandlordTenantId), nameof(FoundHall.HallId), nameof(FoundHall.HallName), nameof(FoundHall.SpaceName),
        nameof(FoundHall.SpaceSlug), nameof(FoundHall.Address), nameof(FoundHall.HallPhotoUrl), nameof(FoundHall.CoverKey), nameof(FoundHall.DistanceKm),
        nameof(FoundHall.HourPriceKopecks), nameof(FoundHall.EveningPriceKopecks), nameof(FoundHall.EveningFrom),
        nameof(FoundHall.Confirmation), nameof(FoundHall.FreeForSearcher), nameof(FoundHall.AmenityKeys), nameof(FoundHall.FreeStartsUtc),
    ];

    [Fact]
    public void FoundHall_CarriesOnlyWhatTheStudioPublishesForRent()
    {
        var actual = typeof(FoundHall).GetProperties().Select(p => p.Name).Where(n => n != "EqualityContract").Order().ToArray();

        Assert.Equal(Published.Order().ToArray(), actual);
    }

    [Fact]
    public void FoundHall_HasNoFieldForWhyAnHourIsBusyOrWhoIsInTheHall()
    {
        var names = typeof(FoundHall).GetProperties().Select(p => p.Name).ToArray();

        Assert.DoesNotContain(names, n => n.Contains("Busy") || n.Contains("Occup") || n.Contains("Kind") || n.Contains("Reason"));
        Assert.DoesNotContain(names, n => n.Contains("Instructor") || n.Contains("Student") || n.Contains("Booking") || n.Contains("Attend"));
        Assert.DoesNotContain(typeof(FoundHall).GetProperties(), p => p.PropertyType == typeof(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId));
    }
}
