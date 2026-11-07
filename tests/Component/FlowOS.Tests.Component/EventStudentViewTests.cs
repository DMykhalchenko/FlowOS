// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #8254 — the not-booked student's sheet, board Detail: hero with the space chip, serif title with «day · time · hall», the strip of three, the teacher and space rows, conditions, nearby, the cancel line.
public sealed class EventStudentViewTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = new(2031, 3, 4, 17, 0, 0, TimeSpan.Zero);

    private static T InUk<T>(Func<T> body)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            return body();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    private AngleSharp.Dom.IElement Draw(
        string spaceName = "Простір Дихання", int booked = 1, long? price = 35000, bool firstFree = false, bool online = false, string? cover = null,
        string? profileSlug = "maria", string? address = "вул. Сагайдачного, 12", string? route = "https://maps.example/?q=1",
        IReadOnlyList<string>? conditions = null, string? nearby = null, string? cancelLine = null) =>
        InUk(() =>
        {
            var cut = Render<EventStudentView>(p => p
                .Add(c => c.Title, "Вечірня віньяса").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddMinutes(75))
                .Add(c => c.SpaceName, spaceName).Add(c => c.HallName, "Світлий зал")
                .Add(c => c.Capacity, 12).Add(c => c.Booked, booked).Add(c => c.PriceKopecks, price)
                .Add(c => c.FirstFree, firstFree).Add(c => c.IsOnline, online).Add(c => c.CoverImageUrl, cover)
                .Add(c => c.TeacherName, "Марія Бондар").Add(c => c.TeacherProfileSlug, profileSlug)
                .Add(c => c.Address, address).Add(c => c.RouteHref, route)
                .Add(c => c.Conditions, conditions).Add(c => c.Nearby, nearby).Add(c => c.CancelLine, cancelLine));
            return cut.Find(".esv");
        });

    [Fact]
    public void TheTitle_IsTheClassName_AndTheWhenLineCarriesTimeAndHall()
    {
        var root = Draw();

        Assert.Equal("Вечірня віньяса", root.QuerySelector("[data-testid=esv-title]")!.TextContent);
        var when = root.QuerySelector("[data-testid=esv-when]")!.TextContent;
        Assert.EndsWith("Світлий зал", when);
        Assert.Contains("–", when);
    }

    [Fact]
    public void TheHero_CarriesTheSpaceChip_OnlyWhenThereIsASpace()
    {
        Assert.Contains("Простір Дихання", Draw().QuerySelector("[data-testid=esv-chip]")!.TextContent);

        Assert.Null(Draw(spaceName: string.Empty).QuerySelector("[data-testid=esv-chip]"));
    }

    [Fact]
    public void TheStrip_HasThreeCells_PlacesPriceFormat()
    {
        var cells = Draw().QuerySelectorAll(".esv-cell").Select(c => c.TextContent.Trim()).ToList();

        Assert.Equal(3, cells.Count);
        Assert.Contains("11 вільно", cells[0]);
        Assert.Contains("350", cells[1]);
        Assert.Contains("у залі", cells[2]);
    }

    [Fact]
    public void AFirstFreeClass_ShowsZeroWithTheThenPrice()
    {
        var priceCell = Draw(firstFree: true).QuerySelectorAll(".esv-cell")[1].TextContent;

        Assert.Contains("0", priceCell);
        Assert.Contains("перше, далі", priceCell);
        Assert.Contains("350", priceCell);
    }

    [Fact]
    public void AFullClass_SaysThereAreNoPlaces_AndAnOnlineClassSaysOnline()
    {
        var cells = Draw(booked: 12, online: true).QuerySelectorAll(".esv-cell").Select(c => c.TextContent.Trim()).ToList();

        Assert.Contains("Місць немає", cells[0]);
        Assert.Contains("онлайн", cells[2]);
    }

    [Fact]
    public void ACoverImage_IsDrawnInTheHero_AndNoCoverDrawsNoImage()
    {
        Assert.Equal("/media/cover.jpg", Draw(cover: "/media/cover.jpg").QuerySelector(".esv-hero-img")!.GetAttribute("src"));
        Assert.Null(Draw().QuerySelector(".esv-hero-img"));
    }

    [Fact]
    public void TheTeacherRow_LinksToTheProfile_AndTheSpaceRowCarriesTheAddressAndRoute()
    {
        var root = Draw();

        var teacher = root.QuerySelector("[data-testid=esv-teacher]")!;
        Assert.Equal("/p/maria", teacher.GetAttribute("href"));
        Assert.Contains("веде заняття", teacher.TextContent);

        var space = root.QuerySelector("[data-testid=esv-space]")!;
        Assert.Contains("вул. Сагайдачного, 12", space.TextContent);
        Assert.Equal("https://maps.example/?q=1", space.QuerySelector("a.esv-route")!.GetAttribute("href"));
    }

    [Fact]
    public void WithoutAddressOrProfile_NothingDeadIsDrawn()
    {
        var root = Draw(address: null, route: null, profileSlug: null);

        Assert.Empty(root.QuerySelectorAll(".esv-route, .esv-chev"));
        Assert.Null(root.QuerySelector("[data-testid=esv-teacher]")!.GetAttribute("href"));
    }

    [Fact]
    public void ConditionsNearbyAndCancelLine_AreDrawnOnlyWhenGiven()
    {
        var bare = Draw();
        Assert.Null(bare.QuerySelector("[data-testid=esv-conds]"));
        Assert.Null(bare.QuerySelector("[data-testid=esv-nearby]"));
        Assert.Null(bare.QuerySelector("[data-testid=esv-cancel]"));

        var full = Draw(conditions: ["генератор", "душ"], nearby: "Поруч: до укриття 3 хв", cancelLine: "Скасування без втрат — до 15:00");
        Assert.Equal(["генератор", "душ"], full.QuerySelectorAll(".esv-cond").Select(c => c.TextContent));
        Assert.Equal("Поруч: до укриття 3 хв", full.QuerySelector("[data-testid=esv-nearby]")!.TextContent);
        Assert.Equal("Скасування без втрат — до 15:00", full.QuerySelector("[data-testid=esv-cancel]")!.TextContent);
    }
}
