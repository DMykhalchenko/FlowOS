// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using FlowOS.Web.Shop;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8757 (3/3) — «Абонементи» and «Замовлення» are drawn by the shared list row of the ListRow board, and ask for no move: the board's «Продовжити» and «Видати» need domain
// moves that do not exist yet (#7332, #7601, #7514), so a pill here would be a key that is refused.
public sealed class ListRowBoardRowTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Day = new(2026, 10, 27, 9, 0, 0, TimeSpan.Zero);

    private static MembershipFeedItem Membership(string? clientName, string? state) => new(
        new TenantMembershipView(Guid.NewGuid(), Guid.NewGuid(), "Тетяна Гнатюк", "Пакет 8", "Active", 2, Day.AddDays(-30), Day.AddDays(20)),
        "Тетяна Гнатюк · залишилось 2", FaceRef: null, ClientName: clientName, StateText: state);

    private static OrderFeedItem Order(string status, string? word = null) => new(
        new TenantOrderView(Guid.NewGuid(), Guid.NewGuid(), "Олена Коваль", status, 45_000, Day, []),
        "Хустина для медитації", word ?? status, "Олена Коваль");

    [Fact]
    public void Membership_DrawsTheHolderAsTheName_AndThePlanAndItsStateAsTheDetail()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Membership("Тетяна Гнатюк", "залишилось 2")));

        Assert.Equal("Тетяна Гнатюк", cut.Find(".lr-name").TextContent.Trim());
        Assert.Equal("Пакет 8 · залишилось 2", cut.Find(".lr-detail").TextContent.Trim());
        Assert.Equal("Т", cut.Find(".lr-disc").TextContent.Trim());
        Assert.Empty(cut.FindAll(".fc-card"));
    }

    [Fact]
    public void Membership_BuiltWithoutTheSourcesWords_StaysOnTheOldCard()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Membership(null, null)));

        Assert.Empty(cut.FindAll(".lr"));
        Assert.NotEmpty(cut.FindAll(".fc-card"));
    }

    [Fact]
    public void Membership_AsksForNoMove_EvenWhereTheHostMayAct()
    {
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, Membership("Тетяна Гнатюк", "залишилось 2"))
            .Add(c => c.OnAction, EventCallback.Factory.Create<FeedRowAction>(this, _ => { })));

        Assert.Empty(cut.FindAll(".lr-pill"));
        Assert.Empty(cut.FindAll(".lr-ring"));
    }

    [Theory]
    [InlineData("Confirmed", "lr-word--ink")]
    [InlineData("Pending", "lr-word--ink")]
    [InlineData("Issued", null)]
    [InlineData("Cancelled", "lr-word--muted")]
    public void Order_DrawsTheClientAsTheName_WhatWasOrderedAndTheTotalAsTheDetail_AndTheStateAtTheEnd(string status, string? tone)
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Order(status, "стан")));

        Assert.Equal("Олена Коваль", cut.Find(".lr-name").TextContent.Trim());
        Assert.Equal($"Хустина для медитації · {AdminMoneyDisplay.Format(45_000)}", cut.Find(".lr-detail").TextContent.Trim());
        var word = cut.Find(".lr-word--status");
        Assert.Equal("стан", word.TextContent.Trim());
        Assert.Equal(tone, word.ClassList.FirstOrDefault(c => c is "lr-word--ink" or "lr-word--muted"));
        Assert.Empty(cut.FindAll(".lr-amount"));
        Assert.Empty(cut.FindAll(".lr-pill"));
    }

    // #11665, boards FeedInterest / DeskFeedInterest: a request the teacher has not answered leads with its time, names the student, says the format and the space under
    // the name and ends in «очікує». No avatar, no eyebrow and no note: the note is the sheet's.
    private static SessionInterestFeedItem Interest(string? space, SessionInterestSide side = SessionInterestSide.Practitioner) => new(
        new SessionInterestInboxRow(
            new SessionInterestRequestDto(
                Guid.NewGuid(), PlatformActorId.New(), PlatformActorId.New(), Day, SessionFormat.Individual, "Після 18:00, будь ласка",
                StudioHintId: space is null ? null : Guid.NewGuid(), RequestStatus.Open, Day.AddHours(-1), ResolvedAtUtc: null, LinkedSessionId: null,
                When: new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null)),
            "Ірина Мороз", space, "Олена Коваль"),
        new StudioTime(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Scheduling:TimeZoneId"] = "UTC" }).Build()),
        side);

    [Fact]
    public void SessionRequest_HasNoClock_NamesTheStudent_SaysWhenFormatAndSpace_AndEndsInWaiting()
    {
        Services.AddSingleton(Interest(null).StudioTime);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Interest("Простір Дихання")));

        Assert.Empty(cut.FindAll(".lr-time")); // D52-X63l: no date, no time column
        Assert.Equal("Ірина Мороз", cut.Find(".lr-name").TextContent.Trim());
        Assert.Equal("Tue · evening · Individual · Простір Дихання", cut.Find(".lr-detail").TextContent.Trim());
        Assert.Equal("waiting", cut.Find(".lr-word.lr-word--waiting").TextContent.Trim());
        Assert.Empty(cut.FindAll(".fc-card"));
        Assert.Empty(cut.FindAll(".lr-disc"));
        Assert.DoesNotContain("Після 18:00", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void SessionRequest_ThatNamesNoSpace_SaysTheFormatAlone()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Interest(null)));

        Assert.Equal("Tue · evening · Individual", cut.Find(".lr-detail").TextContent.Trim());
    }

    [Fact]
    public void SessionRequest_InTheStudentsOwnList_StaysOnTheCard()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Interest("Простір Дихання", SessionInterestSide.Student)));

        Assert.Empty(cut.FindAll(".lr"));
        Assert.NotEmpty(cut.FindAll(".fc-card"));
    }
}
