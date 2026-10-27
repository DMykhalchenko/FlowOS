using Bunit;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8849 / D52-C8 — the calendar link a create form returns to, and the reading of it.
public sealed class CreatedItemTests : FlowOSTestContext
{
    private static readonly Guid Id = Guid.Parse("7f2c1d3e-0b6a-4c1e-9a55-2f0b9d1c8e40");

    [Fact]
    public void CalendarHref_CarriesTheDateAndTheCreatedId()
    {
        Assert.Equal($"/calendar?date=2026-10-14&created={Id}", CreatedItem.CalendarHref(new DateOnly(2026, 10, 14), Id));
    }

    [Fact]
    public void CalendarHref_WithoutAnId_CarriesOnlyTheDate()
    {
        Assert.Equal("/calendar?date=2026-10-14", CreatedItem.CalendarHref(new DateOnly(2026, 10, 14), null));
    }

    [Theory]
    [InlineData("/me/feed?group=host-leases", "/me/feed?group=host-leases&created=7f2c1d3e-0b6a-4c1e-9a55-2f0b9d1c8e40")]
    [InlineData("/me/feed", "/me/feed?created=7f2c1d3e-0b6a-4c1e-9a55-2f0b9d1c8e40")]
    public void WithCreated_NamesTheCreatedItem_AfterTheCellsOwnQuery(string cell, string expected)
    {
        Assert.Equal(expected, CreatedItem.WithCreated(cell, Id));
    }

    [Fact]
    public void WithCreated_WithoutAnId_IsTheCellAsItWas()
    {
        Assert.Equal("/me/feed?group=host-leases", CreatedItem.WithCreated("/me/feed?group=host-leases", null));
    }

    [Fact]
    public void IsCalendar_AcceptsOnlyTheCalendarRoute()
    {
        Assert.True(CreatedItem.IsCalendar("/calendar"));
        Assert.False(CreatedItem.IsCalendar("https://evil.example/calendar"));
        Assert.False(CreatedItem.IsCalendar("/calendar?x=1"));
        Assert.False(CreatedItem.IsCalendar(null));
    }

    [Fact]
    public void DateFromAndCreatedFrom_ReadWhatCalendarHrefWrote()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(CreatedItem.CalendarHref(new DateOnly(2026, 10, 14), Id));

        Assert.Equal(new DateOnly(2026, 10, 14), CreatedItem.DateFrom(nav));
        Assert.Equal(Id, CreatedItem.CreatedFrom(nav));
    }

    [Fact]
    public void DateFromAndCreatedFrom_AreNullForAMalformedQuery()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/calendar?date=not-a-date&created=not-a-guid");

        Assert.Null(CreatedItem.DateFrom(nav));
        Assert.Null(CreatedItem.CreatedFrom(nav));
    }
}
