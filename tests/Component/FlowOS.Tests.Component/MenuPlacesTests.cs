// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class MenuPlacesTests
{
    [Fact]
    public void Row_ForAPersonWithNoRoles_IsLearningAndCreate()
    {
        Assert.Equal([MenuPlaceKind.Learning, MenuPlaceKind.Create], MenuPlaces.Row(hasSpace: false, teaches: false));
    }

    [Fact]
    public void Row_HoldsTeachingAndSpaceOnlyWhenThePersonHasThem()
    {
        Assert.Equal([MenuPlaceKind.Learning, MenuPlaceKind.Teaching, MenuPlaceKind.Create], MenuPlaces.Row(false, true));
        Assert.Equal([MenuPlaceKind.Learning, MenuPlaceKind.Space, MenuPlaceKind.Create], MenuPlaces.Row(true, false));
        Assert.Equal([MenuPlaceKind.Learning, MenuPlaceKind.Teaching, MenuPlaceKind.Space, MenuPlaceKind.Create], MenuPlaces.Row(true, true));
    }

    [Theory]
    [InlineData("me/feed?group=clients", true, true, MenuPlaceKind.Space)]
    [InlineData("admin/payments/checkout", true, true, MenuPlaceKind.Space)]
    [InlineData("practitioner/students", true, true, MenuPlaceKind.Teaching)]
    [InlineData("me/feed?group=schedule", true, true, MenuPlaceKind.Teaching)]
    [InlineData("me/feed?group=enrollments", true, true, MenuPlaceKind.Learning)]
    [InlineData("practitioners", true, true, MenuPlaceKind.Learning)]
    public void Default_IsThePlaceOfTheCurrentPage(string uri, bool hasSpace, bool teaches, MenuPlaceKind expected)
    {
        Assert.Equal(expected, MenuPlaces.Default(uri, hasSpace, teaches));
    }

    [Theory]
    [InlineData("calendar", true, true, MenuPlaceKind.Space)]
    [InlineData("calendar", false, true, MenuPlaceKind.Teaching)]
    [InlineData("calendar", false, false, MenuPlaceKind.Learning)]
    public void Default_ForAPageOfNoPlace_IsThePersonsFirstOwnPlace(string uri, bool hasSpace, bool teaches, MenuPlaceKind expected)
    {
        Assert.Equal(expected, MenuPlaces.Default(uri, hasSpace, teaches));
    }

    [Fact]
    public void Default_NeverNamesAPlaceThePersonDoesNotHold()
    {
        Assert.Equal(MenuPlaceKind.Learning, MenuPlaces.Default("me/feed?group=clients", hasSpace: false, teaches: false));
        Assert.Equal(MenuPlaceKind.Teaching, MenuPlaces.Default("me/feed?group=clients", hasSpace: false, teaches: true));
    }

    [Theory]
    [InlineData("me/calendar", MenuPlaceKind.Teaching, MenuPlaceKind.Teaching)]   // a page of no place: the last pick
    [InlineData("admin/analytics", MenuPlaceKind.Teaching, MenuPlaceKind.Space)]  // a page of a place wins
    [InlineData("me/calendar", MenuPlaceKind.Create, MenuPlaceKind.Space)]        // «+» is never a default
    public void Default_UsesThePickedPlace_OnlyOnAPageOfNoPlace(string uri, MenuPlaceKind picked, MenuPlaceKind expected)
    {
        var kind = picked == MenuPlaceKind.Create ? (MenuPlaceKind?)null : picked;

        Assert.Equal(expected, MenuPlaces.Default(uri, hasSpace: true, teaches: true, kind));
    }

    [Fact]
    public void Default_IgnoresAPickThePersonNoLongerHolds()
    {
        Assert.Equal(MenuPlaceKind.Teaching, MenuPlaces.Default("me/calendar", hasSpace: false, teaches: true, MenuPlaceKind.Space));
    }
}
