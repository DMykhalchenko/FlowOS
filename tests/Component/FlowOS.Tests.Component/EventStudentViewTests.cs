// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #8254, D52-X68 (#12260) — the not-booked student's sheet, boards Detail / DeskDetail: the space over the serif title, the date line, then the sections Де · Веде · Ціна · Місця · Скасувати.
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
        string spaceName = "Простір Дихання", int booked = 1, long? price = 35000, bool firstFree = false, bool online = false, bool payOnSite = false,
        string? profileSlug = "maria", string? address = "вул. Сагайдачного, 12", string? route = "https://maps.example/?q=1",
        IReadOnlyList<string>? conditions = null, string? nearby = null, string? cancelLine = null) =>
        InUk(() =>
        {
            var cut = Render<EventStudentView>(p => p
                .Add(c => c.Title, "Вечірня віньяса").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddMinutes(75))
                .Add(c => c.SpaceName, spaceName).Add(c => c.HallName, "Світлий зал")
                .Add(c => c.Capacity, 12).Add(c => c.Booked, booked).Add(c => c.PriceKopecks, price)
                .Add(c => c.FirstFree, firstFree).Add(c => c.IsOnline, online).Add(c => c.PayOnSiteOnly, payOnSite)
                .Add(c => c.TeacherName, "Марія Бондар").Add(c => c.TeacherProfileSlug, profileSlug)
                .Add(c => c.Address, address).Add(c => c.RouteHref, route)
                .Add(c => c.Conditions, conditions).Add(c => c.Nearby, nearby).Add(c => c.CancelLine, cancelLine));
            return cut.Find(".esv");
        });

    // #13818 (boards DetailCoupon, DeskDetailCoupon)
    [Theory]
    [InlineData(true, false, "Без знижки 350 ₴. Онлайн або на місці.")]
    [InlineData(false, true, "Без знижки 350 ₴. Оплата на місці.")]
    [InlineData(false, false, "Без знижки 350 ₴.")]
    public void AStudentsDiscount_IsThePrice_AndTheListPriceIsTheLineUnderIt(bool anyWay, bool onSiteOnly, string under)
    {
        var row = InUk(() => Render<EventStudentView>(p => p
            .Add(c => c.Title, "Вечірня віньяса").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddMinutes(75))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.Capacity, 12).Add(c => c.Booked, 1).Add(c => c.TeacherName, "Марія Бондар")
            .Add(c => c.PriceKopecks, 35_000).Add(c => c.Coupon, new FlowOS.Web.Booking.CouponOffer(10, 31_500))
            .Add(c => c.PayOnlineOrOnSite, anyWay).Add(c => c.PayOnSiteOnly, onSiteOnly)).Find("[data-testid=esv-price]"));

        Assert.Equal("315 ₴ з вашою знижкою 10 %", row.QuerySelector(".esv-row-name")!.TextContent.Replace('\u00a0', ' '));
        Assert.Equal(under, row.QuerySelector("[data-testid=esv-coupon]")!.TextContent.Replace('\u00a0', ' ').Trim());
        Assert.Empty(row.QuerySelectorAll("[data-testid=esv-pay-onsite]"));
    }

    [Fact]
    public void TheCancelBlock_DrawsNoStrayBrace()
    {
        var cut = Render<EventStudentView>(p => p
            .Add(c => c.Title, "Вечірня віньяса").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddMinutes(75))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.Capacity, 12).Add(c => c.Booked, 1)
            .Add(c => c.TeacherName, "Марія Бондар").Add(c => c.CancelLine, "Безкоштовно до 12:00"));

        Assert.NotNull(cut.Find("[data-testid=esv-cancel]"));   // the positive half: the block is drawn
        Assert.DoesNotContain("}", cut.Find(".esv").TextContent);
    }

    // D52-X44 (#13219, board EventStudentBookedMembership) — only a booked student is told what the class leaves on the membership.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void TheMembershipRow_IsDrawnForABookedClass(bool booked, int rows)
    {
        var cut = Render<EventStudentView>(p => p
            .Add(c => c.Title, "Вечірня віньяса").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddMinutes(75))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.Capacity, 12).Add(c => c.Booked, 1)
            .Add(c => c.TeacherName, "Марія Бондар").Add(c => c.IsBooked, booked).Add(c => c.MembershipLine, "4 of 8 left"));

        Assert.NotNull(cut.Find(".esv-title"));
        Assert.Equal(rows, cut.FindAll("[data-testid=esv-membership]").Count);
    }

    // D52-V2 (boards DetailContactLine, DetailContactPhone).
    private IRenderedComponent<EventStudentView> RenderContact(
        string? line, bool ask = false, string phone = "", string? error = null, Action? onChange = null, Action<string>? onTyped = null) =>
        Render<EventStudentView>(p => p
            .Add(c => c.Title, "Вечірня віньяса").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddMinutes(75))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.Capacity, 12).Add(c => c.Booked, 1)
            .Add(c => c.TeacherName, "Марія Бондар")
            .Add(c => c.ContactLine, line).Add(c => c.ContactChangeLabel, "Змінити")
            .Add(c => c.OnContactChange, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => onChange?.Invoke()))
            .Add(c => c.ContactPhoneAsk, ask).Add(c => c.ContactPhoneLabel, "Телефон для простору · необовʼязково")
            .Add(c => c.ContactPhoneHint, "Простір Дихання побачить його, щоб повідомити про зміни.")
            .Add(c => c.ContactPhone, phone).Add(c => c.ContactPhoneError, error)
            .Add(c => c.ContactPhoneChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create<string>(this, v => onTyped?.Invoke(v))));

    [Fact]
    public void TheContactLine_NamesWhoSeesThePhone_AndChangeAsksTheCaller()
    {
        var changed = 0;
        var cut = RenderContact("Простір Дихання і Марія Бондар побачать ваш телефон.", onChange: () => changed++);

        Assert.Contains("Простір Дихання і Марія Бондар побачать ваш телефон.", cut.Find("[data-testid=esv-contact]").TextContent);
        cut.Find("[data-testid=esv-contact-change]").Click();

        Assert.Equal(1, changed);
        Assert.Empty(cut.FindAll("[data-testid=esv-contact-phone]"));
    }

    [Fact]
    public void WithNoLine_NothingOfItIsDrawn()
    {
        var cut = RenderContact(null);

        Assert.Empty(cut.FindAll("[data-testid=esv-contact]"));
        Assert.Empty(cut.FindAll("[data-testid=esv-contact-phone]"));
    }

    [Fact]
    public void TheOptionalPhoneField_IsDrawnWhenAsked_ReportsWhatIsTyped_AndShowsAnError()
    {
        var typed = new List<string>();
        var cut = RenderContact("Простір Дихання і Марія Бондар побачать ваш телефон.", ask: true, error: "Цей номер належить іншому акаунту.", onTyped: typed.Add);

        var input = cut.Find("#esv-contact-phone-input");
        input.Input("+380501112233");

        Assert.Equal("tel", input.GetAttribute("type"));
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        Assert.Equal(["+380501112233"], typed);
        Assert.Contains("Телефон для простору", cut.Find(".esv-contact-phone-label").TextContent);
        Assert.Equal("Цей номер належить іншому акаунту.", cut.Find("[data-testid=esv-contact-phone-error]").TextContent);
    }

    [Fact]
    public void TheTitle_IsTheClassName_AndTheWhenLineCarriesTimeOnly()
    {
        var root = Draw();

        Assert.Equal("Вечірня віньяса", root.QuerySelector("[data-testid=esv-title]")!.TextContent);
        var when = root.QuerySelector("[data-testid=esv-when]")!.TextContent;
        Assert.Contains("–", when);
        Assert.DoesNotContain("Світлий зал", when);
    }

    [Fact]
    public void TheSpace_StandsOverTheTitle_OnlyWhenThereIsOne_AndTheSheetHasNoCover()
    {
        var root = Draw();
        Assert.Contains("Простір Дихання", root.QuerySelector("[data-testid=esv-chip]")!.TextContent);
        Assert.Empty(root.QuerySelectorAll(".esv-hero, .esv-strip, .esv-dots"));

        // D52-X76 (EventStudentSolo): with no space the teacher stands over the title.
        Assert.Contains("Марія", Draw(spaceName: string.Empty).QuerySelector("[data-testid=esv-chip]")!.TextContent);
    }

    [Fact]
    public void TheSections_AreWhere_Leads_Price_Seats_InThatOrder()
    {
        var heads = Draw(cancelLine: "Без втрат — до 15:00").QuerySelectorAll(".esv-head").Select(h => h.TextContent).ToList();

        Assert.Equal(["Де", "Веде", "Ціна", "Місця", "Скасувати"], heads);
    }

    [Fact]
    public void TheWhereRow_NamesTheSpaceAndHall_AndCarriesAddressConditionsAndNearbyInOneLine()
    {
        var space = Draw(conditions: ["генератор", "душ"], nearby: "до укриття 3 хв").QuerySelector("[data-testid=esv-space]")!;

        Assert.Contains("Простір Дихання · Світлий зал", space.TextContent);
        Assert.Equal("вул. Сагайдачного, 12 · генератор, душ · до укриття 3 хв", space.QuerySelector("[data-testid=esv-where-sub]")!.TextContent);
        Assert.Equal("https://maps.example/?q=1", space.QuerySelector("a.esv-route")!.GetAttribute("href"));
        Assert.Equal("Маршрут", space.QuerySelector("a.esv-route")!.TextContent);
    }

    [Fact]
    public void AnOnlineClass_SaysOnlineInTheWhereRow()
    {
        var space = Draw(online: true, address: null, route: null).QuerySelector("[data-testid=esv-space]")!;

        Assert.Contains("Простір Дихання · онлайн", space.TextContent);
        Assert.Null(space.QuerySelector("[data-testid=esv-where-sub]"));
    }

    [Fact]
    public void ThePrice_IsASumRow_AFirstFreeClassSaysFirstThenPrice_AndOnSiteOnlyIsSaidUnderTheSum()
    {
        var plain = Draw().QuerySelector("[data-testid=esv-price]")!;
        Assert.Contains("350", plain.TextContent);
        Assert.Null(plain.QuerySelector("[data-testid=esv-pay-onsite]"));

        var first = Draw(firstFree: true).QuerySelector("[data-testid=esv-price]")!.TextContent;
        Assert.Contains("Перше заняття — 0", first);
        Assert.Contains("далі 350", first);

        var onSite = Draw(payOnSite: true).QuerySelector("[data-testid=esv-price]")!;
        Assert.Contains("350", onSite.TextContent);
        Assert.Equal("оплата на місці", onSite.QuerySelector("[data-testid=esv-pay-onsite]")!.TextContent);
    }

    [Fact]
    public void TheSeats_SayFreeOfAll_NeverNames_AndAFullClassSaysThereAreNone()
    {
        var seats = Draw().QuerySelector("[data-testid=esv-seats]")!.TextContent;
        Assert.Contains("Вільно 11 з 12", seats);
        Assert.Contains("Імен учнів не показуємо.", seats);

        Assert.Contains("Місць немає", Draw(booked: 12).QuerySelector("[data-testid=esv-seats]")!.TextContent);
    }

    [Fact]
    public void TheTeacherRow_LinksToTheProfile_WithAChevron_AndNoProfileDrawsNoLink()
    {
        var teacher = Draw().QuerySelector("[data-testid=esv-teacher]")!;
        Assert.Equal("/p/maria", teacher.GetAttribute("href"));
        Assert.Contains("Марія Бондар", teacher.TextContent);
        Assert.Contains("викладач", teacher.TextContent);
        Assert.NotNull(teacher.QuerySelector(".esv-chev"));

        var bare = Draw(address: null, route: null, profileSlug: null);
        Assert.Empty(bare.QuerySelectorAll(".esv-route, .esv-chev"));
        Assert.Null(bare.QuerySelector("[data-testid=esv-teacher]")!.GetAttribute("href"));
    }

    [Fact]
    public void TheCancelSection_IsDrawnOnlyWithALine()
    {
        var bare = Draw();
        Assert.Null(bare.QuerySelector("[data-testid=esv-cancel]"));
        Assert.DoesNotContain("Скасувати", bare.QuerySelectorAll(".esv-head").Select(h => h.TextContent));

        Assert.Equal("Без втрат — до 15:00", Draw(cancelLine: "Без втрат — до 15:00").QuerySelector("[data-testid=esv-cancel]")!.TextContent);
    }
}
