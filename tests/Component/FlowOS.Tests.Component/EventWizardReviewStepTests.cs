// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #7317 step 5 «Перевірка» (slice S5) — the read-out of the four steps, each row with «Змінити» that jumps back to that
// step. It holds no state: the values are the model's and the hall/teacher NAMES come from the lists the host loads.
// (The test context runs the default resource, so the labels assert the English values.)
public sealed class EventWizardReviewStepTests : FlowOSTestContext
{
    private static readonly Guid HallId = Guid.NewGuid();
    private static readonly Guid TeacherId = Guid.NewGuid();
    private static readonly IReadOnlyList<HallDto> Halls = [new(HallId, "Світлий зал", 14, null, null, [])];
    private static readonly IReadOnlyList<StudioInstructorDto> Teachers = [new(TeacherId, "Марія Бондар", null)];
    private static readonly IReadOnlyList<FlowOS.Web.Components.Shared.PickerOption<string>> Disciplines =
        [new("vinyasa", "Віньяса"), new("hatha", "Хатха-йога")];

    private readonly List<int> _edited = [];

    private static EventWizardModel Model()
    {
        var m = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));
        m.Title = "Вечірня віньяса";
        m.Discipline = "vinyasa";
        m.InstructorId = TeacherId;
        m.HallId = HallId;
        m.HallCapacity = 14;
        m.Seats = 14;
        m.Price = 350m;
        return m;
    }

    private static EventWizardModel OfType(EventType type)
    {
        var m = Model();
        m.Type = type;
        return m;
    }

    private static EventWizardModel SeveralDays()
    {
        var m = Model();
        m.SetPickedDays([new DateOnly(2026, 10, 14), new DateOnly(2026, 10, 21)], new DateOnly(2026, 10, 14));
        return m;
    }

    private IRenderedComponent<EventWizardReviewStep> RenderReview(EventWizardModel model) =>
        Render<EventWizardReviewStep>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.Halls, Halls)
            .Add(x => x.Instructors, Teachers)
            .Add(x => x.Disciplines, Disciplines)
            .Add(x => x.OnEdit, EventCallback.Factory.Create<int>(this, _edited.Add)));

    private static string Row(IRenderedComponent<EventWizardReviewStep> cut, int index) =>
        cut.FindAll(".wzr-text")[index].TextContent;

    [Fact]
    public void ShowsFiveRows_EachWithAnEditLink()
    {
        var cut = RenderReview(Model());

        Assert.Equal(5, cut.FindAll(".wzr-row").Count);
        Assert.Equal(5, cut.FindAll(".wzr-change").Count);
    }

    [Fact]
    public void TheLabels_AreTheFiveStepNames()
    {
        var cut = RenderReview(Model());

        var labels = cut.FindAll(".wzr-lbl").Select(e => e.TextContent).ToArray();
        Assert.Equal(["What", "When", "Where", "Who", "Seats & price"], labels);
    }

    // Boards EventReview / EditOverview: the green card with the organiser's chip and the class's name stands above the five rows, each row a label over its value.
    [Fact]
    public void TheCover_NamesTheClass_AndStandsAboveTheRows()
    {
        var cut = RenderReview(Model());

        Assert.Equal("Вечірня віньяса", cut.Find(".wzr-cover .wzr-name").TextContent);
        Assert.NotEmpty(cut.Find(".wzr-cover .wzr-chip").TextContent);
        Assert.Equal(5, cut.FindAll(".wzr-row .wzr-main > .wzr-lbl + .wzr-text").Count);
    }

    [Fact]
    public void AnUntitledClass_CoverNamesItAsUntitled()
    {
        var m = Model();
        m.Title = " ";

        Assert.NotEqual(string.Empty, RenderReview(m).Find(".wzr-cover .wzr-name").TextContent.Trim());
    }

    [Fact]
    public void WhatRow_NamesTheDisciplineAndTitle()
    {
        var what = Row(RenderReview(Model()), 0);

        Assert.Contains("Віньяса", what);          // the single-part discipline, by label not slug
        Assert.Contains("Вечірня віньяса", what);
    }

    [Fact]
    public void WhoRow_ResolvesTheTeacherName()
    {
        Assert.Contains("Марія Бондар", Row(RenderReview(Model()), 3));
    }

    [Fact]
    public void WhereRow_ResolvesTheChosenHallName()
    {
        Assert.Contains("Світлий зал", Row(RenderReview(Model()), 2));
    }

    [Fact]
    public void WhereRow_ReadsOnline_ForAnOnlineClass()
    {
        var m = Model();
        m.SetFormat(EventFormat.Online);
        m.MeetingLink = "meet.google.com/abc";

        Assert.Contains("online", Row(RenderReview(m), 2));
    }

    [Fact]
    public void SeatsPriceRow_ShowsSeatsInHallAndThePrice()
    {
        var text = Row(RenderReview(Model()), 4);

        Assert.Contains("14", text);
        Assert.Contains("350", text);
    }

    [Fact]
    public void AFreeClass_ReadsFree()
    {
        var m = Model();
        m.Price = 0m;

        Assert.Contains("Free", Row(RenderReview(m), 4));
    }

    // «Індивідуальне» is one seat by definition (step 4 hides the «Місць» control); the review states only the price so the
    // seat count does not restate what «What» already says.
    [Fact]
    public void Individual_ShowsOnlyThePrice_NotTheOneSeat()
    {
        var m = Model();
        m.Type = EventType.Individual;

        var text = Row(RenderReview(m), 4);

        Assert.Contains("350", text);
        Assert.DoesNotContain("in the hall", text);
    }

    [Fact]
    public void EditOnARow_RaisesTheStepItEdits()
    {
        var cut = RenderReview(Model());

        cut.FindAll(".wzr-change")[1].Click(); // «When»

        Assert.Equal([2], _edited);
    }

    // Both «Хто» and «Місця й ціна» edit step 4 (the mockup splits them into two rows).
    [Fact]
    public void BothWhoAndSeatsPrice_EditStepFour()
    {
        var cut = RenderReview(Model());

        cut.FindAll(".wzr-change")[3].Click(); // «Who»
        cut.FindAll(".wzr-change")[4].Click(); // «Seats & price»

        Assert.Equal([4, 4], _edited);
    }

    // A new class says what «Чернетка» / «Створити заняття» do; an existing class has neither, so its overview says what a change does to those already
    // booked (board W1-M5-06 EditOverview). Both notes are asserted by text, so a swap or a missing note cannot pass (#7317 E2).
    [Fact]
    public void TheNote_ForANewClassIsTheDraftNote_AndForAnExistingOneItIsTheNotifyNote()
    {
        var created = RenderReview(Model()).Find(".wzr-note").TextContent;
        Assert.Contains("Draft", created);
        Assert.DoesNotContain("notifies", created);

        var existing = EventWizardModel.FromSlot(
            new SlotEditDto(Guid.NewGuid(), "Вечірня віньяса", DateTimeOffset.UtcNow.AddDays(2), DateTimeOffset.UtcNow.AddDays(2).AddHours(1), 14, HallId, "vinyasa",
                null, "BookingOpen", null, null, TeacherId), DateTime.Now.AddDays(2), hallCapacity: 14);

        var cut = RenderReview(existing);

        Assert.NotEmpty(cut.FindAll(".wzr-row"));
        var edited = cut.Find(".wzr-note").TextContent;
        Assert.Contains("notifies those booked", edited);
        Assert.DoesNotContain("Draft", edited);
    }

    // #8251 (board EditOverviewFeed) — «Показувати в стрічці простору» is a switch of an EXISTING class's overview, before the note; a new class has none (it is created open and shown).
    [Fact]
    public void TheFeedSwitch_IsOnTheOverviewOfAnExistingClassOnly_AndWritesTheModel()
    {
        Assert.Empty(RenderReview(Model()).FindAll("button[role='switch']"));

        var existing = EventWizardModel.FromSlot(
            new SlotEditDto(Guid.NewGuid(), "Вечірня віньяса", new DateTimeOffset(2031, 3, 12, 17, 0, 0, TimeSpan.Zero), new DateTimeOffset(2031, 3, 12, 18, 0, 0, TimeSpan.Zero), 14, HallId, "vinyasa",
                null, "BookingOpen", null, null, TeacherId, IncludeInPublicFeed: true), new DateTime(2031, 3, 10), hallCapacity: 14);
        var cut = RenderReview(existing);

        var sw = cut.Find("button[role='switch']");
        Assert.Equal("true", sw.GetAttribute("aria-checked"));
        Assert.Contains("Show in the space's feed", cut.Markup);

        sw.Click();

        Assert.False(existing.IncludeInPublicFeed);
        Assert.True(existing.OriginalIncludeInPublicFeed);
        Assert.Equal("false", cut.Find("button[role='switch']").GetAttribute("aria-checked"));
    }

    [Theory]
    [InlineData(true, 350, true)]
    [InlineData(true, 0, false)]
    [InlineData(false, 350, false)]
    public void TheSeatsAndPriceRow_CarriesTheTrialSuffix_OnlyForAPricedClassUnderAPolicy(bool policy, int price, bool expected)
    {
        var model = Model();
        model.Price = price;

        var cut = Render<EventWizardReviewStep>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.Halls, Halls)
            .Add(x => x.Instructors, Teachers)
            .Add(x => x.Disciplines, Disciplines)
            .Add(x => x.StudioTrialPolicy, policy));

        var rows = cut.FindAll(".wzr-row");
        Assert.Equal(5, rows.Count);
        Assert.Contains("14", rows[^1].TextContent);   // the seats-and-price row is the fifth and last
        Assert.Equal(expected, rows[^1].TextContent.Contains("first class free"));
        Assert.DoesNotContain("first class free", string.Concat(rows.Take(4).Select(r => r.TextContent)));
    }

    // #11235 (owner 2026-11-22, #11190), corrected by #11986 (owner 2026-12-02; #12055) — the trial suffix is for an ordinary class, one-off or recurring (a series being
    // made, several days, and a class that already belongs to one): an individual and a masterclass show the price alone, though the studio's policy is on and the
    // price is above zero. The class case is the positive half of the same test, so a missing selector cannot pass the absences.
    [Theory]
    [InlineData("class", true)]
    [InlineData("individual", false)]
    [InlineData("masterclass", false)]
    [InlineData("series", true)]
    [InlineData("inseries", true)]
    public void TheTrialSuffix_IsShownForAnOrdinaryClassOnly(string kind, bool expected)
    {
        var model = kind switch
        {
            "individual" => OfType(EventType.Individual),
            "masterclass" => OfType(EventType.Masterclass),
            "series" => SeveralDays(),
            "inseries" => EventWizardModel.FromSlot(
                new SlotEditDto(Guid.NewGuid(), "Вечірня віньяса", new DateTimeOffset(2031, 3, 12, 17, 0, 0, TimeSpan.Zero), new DateTimeOffset(2031, 3, 12, 18, 0, 0, TimeSpan.Zero), 14, HallId, "vinyasa",
                    35000, "BookingOpen", null, null, TeacherId) with
                { InSeries = true, FollowingCount = 2 }, new DateTime(2031, 3, 10), hallCapacity: 14),
            _ => Model(),
        };

        var cut = Render<EventWizardReviewStep>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.Halls, Halls)
            .Add(x => x.Instructors, Teachers)
            .Add(x => x.Disciplines, Disciplines)
            .Add(x => x.StudioTrialPolicy, true));

        var priceRow = cut.FindAll(".wzr-row")[^1].TextContent;
        Assert.Contains("350", priceRow);
        Assert.Equal(expected, priceRow.Contains("first class free"));
    }

    // #7431 — a personal class in a RENTED hall names that hall on the review, not the studio's own halls list (which it does not have).
    [Fact]
    public void APersonalClassInARentedHall_NamesTheRentalOnTheWhereRow()
    {
        var model = Model();
        model.SetOrganiser(EventOrganiser.Self);
        var rental = new WizardRental(Guid.NewGuid(), Guid.NewGuid(), "Камерний зал", "Йога-лофт «Тиша»", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        model.SetRental(rental.StudioTenantId, rental.HallId);

        var cut = Render<EventWizardReviewStep>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.Halls, Halls)
            .Add(x => x.Rentals, [rental])
            .Add(x => x.Instructors, Teachers)
            .Add(x => x.Disciplines, Disciplines));

        Assert.Contains("Камерний зал", Row(cut, 2));
    }

    // #7431 S6b, board EventOrgReq: a request names the studio asked first, says the hall is the studio's to assign, and the «Хто» is the teacher herself.
    [Fact]
    public void ARequest_NamesTheStudio_TheHallTheStudioAssigns_AndTheTeacherHerself()
    {
        var model = Model();
        model.SetRequestedStudio(Guid.NewGuid(), "Йога-лофт «Тиша»");
        model.Price = 350m;
        var cut = Render<EventWizardReviewStep>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.Halls, Halls)
            .Add(x => x.Instructors, Teachers)
            .Add(x => x.Disciplines, Disciplines)
            .Add(x => x.OwnName, "Марія Бондар")
            .Add(x => x.OnEdit, EventCallback.Factory.Create<int>(this, _edited.Add)));

        Assert.Equal(6, cut.FindAll(".wzr-row").Count);
        Assert.Contains("needs confirmation", cut.FindAll(".wzr-lbl")[0].TextContent);
        Assert.Equal("Йога-лофт «Тиша» · request", Row(cut, 0));
        Assert.Equal("Йога-лофт «Тиша» · the studio assigns the hall", Row(cut, 3));
        Assert.Equal("Марія Бондар", Row(cut, 4));
        Assert.DoesNotContain("in the hall", Row(cut, 5));
        Assert.Contains("The studio will see the request", cut.Find(".wzr-note").TextContent);
    }

    [Fact]
    public void ARequest_WithAFreeFirstClass_SaysSoBesideThePrice()
    {
        var model = Model();
        model.SetRequestedStudio(Guid.NewGuid(), "Студія");
        model.Price = 350m;
        model.Trial = EventTrial.Free;

        var cut = RenderReview(model);

        Assert.Contains("350", Row(cut, 5));
        Assert.True(Row(cut, 5).Split(" · ").Length == 3);
    }

    // #10112 (board EditOverview) — the overview of a class of a teacher without a studio: the «Де» row shows the address without «Змінити» (it cannot change once saved), «Хто» is her
    // own name, and there is no feed switch (the class has no space to be shown in).
    [Fact]
    public void AVenuelessClass_ShowsItsAddressLocked_ItsTeacherByName_AndNoFeedSwitch()
    {
        var start = new DateTimeOffset(2031, 3, 12, 17, 0, 0, TimeSpan.Zero);
        var model = EventWizardModel.FromVenuelessSlot(
            new SlotEditDto(Guid.NewGuid(), "Вечірня віньяса", start, start.AddHours(1), 8, null, "vinyasa", 35000, "BookingOpen", Location: "вул. Хрещатик, 1"),
            new DateTime(2031, 3, 12, 19, 0, 0));

        var cut = Render<EventWizardReviewStep>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.Disciplines, Disciplines)
            .Add(x => x.OwnName, "Марія Бондар")
            .Add(x => x.OnEdit, EventCallback.Factory.Create<int>(this, _edited.Add)));

        Assert.Equal(5, cut.FindAll(".wzr-row").Count);
        Assert.Equal(4, cut.FindAll(".wzr-change").Count);
        Assert.Equal("вул. Хрещатик, 1", Row(cut, 2).Trim());
        Assert.Empty(cut.Find(".wzr-row:nth-of-type(4)").QuerySelectorAll(".wzr-change"));
        Assert.Contains("Марія Бондар", Row(cut, 3));
        Assert.Empty(cut.FindAll("button[role='switch']"));
    }
}

