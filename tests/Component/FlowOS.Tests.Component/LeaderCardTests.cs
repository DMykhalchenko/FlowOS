// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13737, D52-K31 (boards LeaderCard, LeaderCardInstructor) — the page of one leader. The clock stands on Wednesday 9 December 2026, 10:00 in Kyiv.
public sealed class LeaderCardTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 8, 0, 0, TimeSpan.Zero);

    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _id = Guid.NewGuid();
    private readonly ILeaderCardClient _cards = Substitute.For<ILeaderCardClient>();

    public LeaderCardTests()
    {
        Services.AddSingleton(_cards);
        Services.AddSingleton(new StudioTime(new ConfigurationBuilder().Build(), new At(Now)));
    }

    private sealed class At(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private StudioLeaderDto Teacher(int future = 0, params string[] disciplines) => new(_id, "Марія Бондар", Guid.NewGuid(), null, null, false, future, disciplines);

    private StudioLeaderDto Instructor(string? phone = null) => new(_id, "Остап Гнатюк", null, null, phone, false, 0, []);

    private static LeaderCardClass Class(int day, int hour, string title = "Віньяса", string? hall = "Камерний зал", int booked = 9, int? came = null, int month = 12) =>
        new(Guid.NewGuid(), new DateTimeOffset(2026, month, day, hour, 0, 0, TimeSpan.Zero), title, hall, 12, booked, came);

    private IRenderedComponent<LeaderCard> Open(LeaderCardDto? card, Action<StudioLeaderDto>? onContacts = null)
    {
        _cards.GetAsync(_tenant, _id, Arg.Any<CancellationToken>()).Returns(card);
        var cut = Render<LeaderCard>(p => p
            .Add(c => c.TenantId, _tenant).Add(c => c.LeaderId, _id)
            .Add(c => c.OnChanged, () => { }).Add(c => c.OnClose, () => { })
            .Add(c => c.OnRemove, _ => { }).Add(c => c.OnContacts, onContacts ?? (_ => { })));
        return cut;
    }

    // The two lines of a row are separate blocks on screen, so their texts are read apart.
    private static string Text(IRenderedComponent<LeaderCard> cut, string row) =>
        string.Join(' ', cut.Find($"[data-testid=leader-card-{row}]").Descendants<AngleSharp.Dom.IText>().Select(t => t.Data.Trim()).Where(t => t.Length > 0));

    [Fact]
    public void ATeachersRows_SayTheWeek_TheNextClass_TheMonth_AndTheCollaboration()
    {
        // Monday's class is over and closed; Thursday's is the next; the 14th is another week.
        var cut = Open(new LeaderCardDto(Teacher(3, "віньяса", "хатха"), "Простір Дихання",
            [Class(7, 8, came: 10), Class(10, 16), Class(12, 8), Class(14, 16)],
            [Class(7, 8, came: 10), Class(2, 8, came: 7), Class(28, 8, came: 5, month: 11)],
            "maria", new DateTimeOffset(2026, 3, 3, 9, 0, 0, TimeSpan.Zero)));

        Assert.Equal("teacher · leads 3 classes", cut.Find(".lc-sub").TextContent);
        Assert.Contains("Простір Дихання", cut.Find("[data-testid=leader-card-back]").TextContent);
        Assert.Equal("/practitioner/instructors", cut.Find("[data-testid=leader-card-back]").GetAttribute("href"));
        Assert.Contains("3 classes this week", Text(cut, "schedule"));
        Assert.Contains("18:00 · Віньяса Камерний зал · 9 of 12 booked", Text(cut, "next"));
        Assert.StartsWith("Led 2 classes in December last one ", Text(cut, "led"));
        Assert.EndsWith("· 10 came", Text(cut, "led"));
        Assert.EndsWith("віньяса, хатха", Text(cut, "disciplines"));
        Assert.Equal("/p/maria", cut.Find("[data-testid=leader-card-profile]").GetAttribute("href"));
        Assert.Contains("since", Text(cut, "since"));
        Assert.Empty(cut.FindAll("[data-testid=leader-card-contacts]"));
    }

    [Fact]
    public void TheNextClass_LeadsToTheClass()
    {
        var next = Class(10, 16);
        var cut = Open(new LeaderCardDto(Teacher(1), "S", [Class(9, 5), next], [], null, null));

        Assert.Equal($"/me/event/{next.SlotId}", cut.Find("[data-testid=leader-card-next]").GetAttribute("href"));
    }

    [Fact]
    public void ALeaderWithNothingYet_SaysSo_AndTheseLinesOpenNothing()
    {
        var cut = Open(new LeaderCardDto(Teacher(), "S", [], [], null, null));

        Assert.Equal("Schedule no classes ahead", Text(cut, "schedule"));
        Assert.Equal("Led no classes led yet", Text(cut, "led"));
        Assert.Empty(cut.FindAll(".lc-line--act"));
        Assert.Empty(cut.FindAll("[data-testid=leader-card-next], [data-testid=leader-card-profile], [data-testid=leader-card-since], [data-testid=leader-card-disciplines]"));
    }

    [Fact]
    public void AnEmptyWeek_SaysHowManyAreAhead_AndAMonthWithoutClassesKeepsTheLastOne()
    {
        var cut = Open(new LeaderCardDto(Teacher(2), "S", [Class(14, 16), Class(16, 16)], [Class(28, 8, came: 5, month: 11)], null, null));

        Assert.Equal("Schedule no classes this week 2 classes ahead", Text(cut, "schedule"));
        Assert.StartsWith("Led none in December yet last one", Text(cut, "led"));
    }

    [Theory]
    [InlineData("schedule", 2, "9 of 12 booked")]
    [InlineData("led", 1, "10 came")]
    public void TheLinesOfClasses_OpenTheirList_WhoseRowsOpenTheClass(string row, int count, string right)
    {
        var led = Class(7, 8, came: 10);
        var ahead = Class(10, 16);
        var cut = Open(new LeaderCardDto(Teacher(1), "S", [led, ahead], [led], null, null));

        cut.Find($"[data-testid=leader-card-{row}]").Click();

        var rows = cut.FindAll("[data-testid=leader-class]");
        Assert.Equal(count, rows.Count);
        Assert.Contains(right, rows[^1].TextContent);
        Assert.Equal($"/me/event/{(row == "led" ? led : ahead).SlotId}", rows[^1].GetAttribute("href"));
    }

    [Fact]
    public void AnInstructor_HasContactsAndTheSwitch_AndTheContactsOpenTheForm()
    {
        StudioLeaderDto? asked = null;
        var cut = Open(new LeaderCardDto(Instructor("+380671231245"), "S", [], [], null, null), l => asked = l);

        Assert.Equal("Contacts Остап Гнатюк +380671231245 · edit", Text(cut, "contacts"));
        Assert.Single(cut.FindAll("button[name=leader-show]"));

        cut.Find("[data-testid=leader-card-contacts]").Click();

        Assert.Equal(_id, asked!.Id);
    }

    [Fact]
    public void AnotherSpacesLeader_IsNotFound()
    {
        var cut = Open(null);

        Assert.NotEmpty(cut.Find("[data-testid=leader-card-not-found]").TextContent);
        Assert.Empty(cut.FindAll(".lc-line"));
    }

    [Fact]
    public void AFailedRead_OffersARetry_NotTheNotFoundLine()
    {
        _cards.GetAsync(_tenant, _id, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));
        var cut = Render<LeaderCard>(p => p
            .Add(c => c.TenantId, _tenant).Add(c => c.LeaderId, _id)
            .Add(c => c.OnChanged, () => { }).Add(c => c.OnClose, () => { }).Add(c => c.OnRemove, _ => { }).Add(c => c.OnContacts, _ => { }));

        Assert.Contains("Could not open", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid=leader-card-not-found]"));
    }

    [Fact]
    public void TheWeekLine_JoinsTheDaysOfOneHour()
    {
        DateTimeOffset At(int day, int hour, int minute) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(2));

        Assert.Equal("вт і чт, 18:30 · сб, 10:00",
            LeaderWeek.Line([At(12, 10, 0), At(10, 18, 30), At(8, 18, 30)], "і", CultureInfo.GetCultureInfo("uk-UA")));
        Assert.Equal(new DateTime(2026, 12, 7), LeaderWeek.Monday(new DateTime(2026, 12, 13)));
        Assert.Equal(new DateTime(2026, 12, 7), LeaderWeek.Monday(new DateTime(2026, 12, 7)));
    }
}
