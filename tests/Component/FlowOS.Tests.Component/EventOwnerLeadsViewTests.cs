// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// Board EventOwnerLeads (DEC-377 / #8350): the host who leads her own class sees ONE detail — the leader's set (the booked list with the students' notes) united with the space's (the sum).
public sealed class EventOwnerLeadsViewTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(3);

    private static ClassRosterRow Row(string name, BookingPaymentMark pay, bool first = false, string? note = null, long paid = 0)
        => new(Guid.NewGuid(), Guid.NewGuid(), name, first, "Confirmed", note, pay, null, paid);

    private static ClassRosterView Roster(IReadOnlyList<ClassRosterRow> rows, int queued = 0, long? sum = 270000)
        => new(ClassRosterRole.LeaderAndSpace, 12, rows.Count, queued, rows.Count(r => r.Payment == BookingPaymentMark.Paid), rows.Count(r => r.Payment == BookingPaymentMark.Membership),
            rows.Count(r => r.Payment == BookingPaymentMark.AwaitingPayment), sum, rows,
            [.. Enumerable.Range(1, queued).Select(i => new ClassRosterQueueRow(i, Guid.NewGuid(), $"Черга {i}"))]);

    private IRenderedComponent<EventOwnerLeadsView> Draw(ClassRosterView roster, bool canAdd = false)
        => Render<EventOwnerLeadsView>(p => p
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.HallName, "Світлий зал")
            .Add(c => c.LeaderName, "Олена Коваль")
            .Add(c => c.Roster, roster)
            .Add(c => c.CanAdd, canAdd)
            .Add(c => c.OnAdd, EventCallback.Empty));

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

    [Fact]
    public void TheStrip_SaysBookedPaidQueuedAndTheSum()
    {
        var cut = Draw(Roster([Row("Ірина Шевчук", BookingPaymentMark.Paid, paid: 30000), Row("Анна Мороз", BookingPaymentMark.Membership)], queued: 2));

        var cells = cut.FindAll(".eol-cell").Select(c => c.TextContent.Replace(" ", " ")).ToList();
        Assert.Equal(4, cells.Count);
        Assert.Contains("2 / 12", cells[0]);
        Assert.Contains("1", cells[1]);
        Assert.Contains("2", cells[2]);
        Assert.Contains("2 700 ₴", cells[3]);
    }

    [Fact]
    public void ARow_ShowsTheNote_TheFirstTimeBadge_AndWhatThePersonPaid()
    {
        var cut = Draw(Roster([Row("Ірина Шевчук", BookingPaymentMark.Paid, first: true, note: "після травми коліна", paid: 30000)]));

        var row = cut.FindAll(".eol-row").Last().TextContent.Replace(" ", " ");
        Assert.Contains("Ірина Шевчук", row);
        Assert.Contains("note: після травми коліна", row);
        Assert.Contains("first time", row);
        Assert.Contains("paid", row);
        Assert.Contains("300 ₴", row);
    }

    [Fact]
    public void AMembershipSeat_IsNotMoney_AndAnUnpaidOneIsMarked()
    {
        var cut = Draw(Roster([Row("Анна Мороз", BookingPaymentMark.Membership), Row("Тетяна Гнатюк", BookingPaymentMark.AwaitingPayment)]));

        var rows = cut.FindAll(".eol-row").TakeLast(2).Select(r => r.TextContent).ToList();
        Assert.Contains("membership", rows[0]);
        Assert.DoesNotContain("₴", rows[0]);
        Assert.Contains("unpaid", rows[1]);
        Assert.Single(cut.FindAll(".eol-badge--owed"));
    }

    [Fact]
    public void MoreThanThree_ShowsThree_AndTheLinkSaysHowManyMoreAndTheQueue_ThenTheRestOpens()
    {
        var rows = Enumerable.Range(1, 9).Select(i => Row($"Учень {i}", BookingPaymentMark.Paid, paid: 30000)).ToList();
        var cut = Draw(Roster(rows, queued: 2));

        Assert.Equal(3, cut.FindAll(".eol-row").Count - 1);   // minus the leader's row
        var more = cut.Find(".eol-more");
        Assert.Equal("6 more booked · Queue 2", more.TextContent);

        more.Click();

        Assert.Equal(9 + 2, cut.FindAll(".eol-row").Count - 1);   // all nine and the two in the queue
        Assert.Equal("true", cut.Find(".eol-more").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void WithThreeOrFewerAndNoQueue_ThereIsNoLink()
    {
        var cut = Draw(Roster([Row("Анна Мороз", BookingPaymentMark.Membership)]));

        Assert.Empty(cut.FindAll(".eol-more"));
    }

    [Fact]
    public void TheAddEntry_TakesThePlaceOfTheHint_OnlyWhereTheHostMayAdd()
    {
        var withAdd = Draw(Roster([Row("Анна Мороз", BookingPaymentMark.Membership)]), canAdd: true);
        var without = Draw(Roster([Row("Анна Мороз", BookingPaymentMark.Membership)]), canAdd: false);

        Assert.Single(withAdd.FindAll(".eol-add"));
        Assert.Empty(withAdd.FindAll(".eol-hint"));
        Assert.Empty(without.FindAll(".eol-add"));
        Assert.Single(without.FindAll(".eol-hint"));
    }

    [Fact]
    public void TheLeaderRow_SaysYouAreTheOwner_AndOffersNoSubstitution()
    {
        var cut = Draw(Roster([Row("Анна Мороз", BookingPaymentMark.Membership)]));

        var leader = cut.FindAll(".eol-row").First();
        Assert.Contains("Олена Коваль", leader.TextContent);
        Assert.Contains("you · space owner", leader.TextContent);
        Assert.Empty(leader.QuerySelectorAll("button, a"));   // «Замінити ведучу» opens a flow that is not built — a task under #8294
    }

    [Fact]
    public void EveryVisibleLabel_IsUkrainian_WithNoLatinWord()
    {
        var texts = InUk(() =>
        {
            var cut = Draw(Roster(
                [Row("Ірина Шевчук", BookingPaymentMark.Paid, first: true, note: "коліно", paid: 30000), Row("Анна Мороз", BookingPaymentMark.Membership),
                 Row("Тетяна Гнатюк", BookingPaymentMark.AwaitingPayment), Row("Четверта", BookingPaymentMark.Paid, paid: 100)], queued: 2), canAdd: false);
            return cut.FindAll(".eol-eyebrow, .eol-cap, .eol-sub, .eol-badge, .eol-pay, .eol-hint, .eol-label span, .eol-more, .eol-note")
                .Select(e => e.TextContent.Replace(" ", " ").Trim()).ToList();
        });

        Assert.Contains(texts, t => t.StartsWith("Простір Дихання · ви ведете"));
        Assert.Contains("записано", texts);
        Assert.Contains("оплатили", texts);
        Assert.Contains("у черзі", texts);
        Assert.Contains("сума", texts);
        Assert.Contains("ви · власник простору", texts);
        Assert.Contains("вперше", texts);
        Assert.Contains("не оплачено", texts);
        Assert.Contains("Ще 1 записаний · Черга 2", texts);
        // The names and the notes are the people's own words; everything else is ours, and has no Latin letter in it.
        Assert.All(texts.Where(t => !t.Contains("Простір Дихання") && !t.Contains("нотатка")),
            t => Assert.DoesNotMatch("[A-Za-z]", t.Replace("₴", string.Empty)));
    }
}
