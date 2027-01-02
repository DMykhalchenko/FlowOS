// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Integrations;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #7317 step 2 — the rules of «Коли», held by the model so they are tested without a page. Times are the studio's wall clock.
public sealed class EventWizardModelTests
{
    private static readonly DateTime Now = new(2026, 10, 14, 17, 25, 40);

    private static EventWizardModel Valid() => EventWizardModel.CreateDefault(Now);

    // #8543. 02:30 in Kyiv on the spring-forward night (2027-03-28): the next full hour, 03:00, does not exist. The suggestion skips to 04:00, and an hour-long
    // class from there ends at 05:00 — it used to begin and end at the same instant.
    [Theory]
    [InlineData("2027-03-28T00:30:00Z", 4)]
    [InlineData("2027-03-27T23:30:00Z", 2)]
    [InlineData("2026-07-15T09:20:00Z", 13)]
    public void TheDefaultFromTheStudioClock_NeverBeginsAtAWallTimeTheZoneSkips_AndLastsARealHour(string now, int startHour)
    {
        var kyiv = new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());

        var model = EventWizardModel.CreateDefault(kyiv, DateTimeOffset.Parse(now));

        Assert.Equal(new TimeOnly(startHour, 0), model.Start);
        Assert.Equal(TimeSpan.FromHours(1), kyiv.FromWallClock(model.EndLocal) - kyiv.FromWallClock(model.StartLocal));
    }

    [Fact]
    public void TheDefaultIsTheNextFullHour_OnTheStudiosToday_AndIsNotRefused()
    {
        var model = Valid();

        Assert.Equal(new DateOnly(2026, 10, 14), model.Date);
        Assert.Equal(new TimeOnly(18, 0), model.Start);
        Assert.Equal(EventWizardModel.DefaultDurationMinutes, model.DurationMinutes);
        Assert.False(model.IsSeries);
        Assert.Empty(model.ValidateWhen(Now));
    }

    [Fact]
    public void AtTwentyThreeThirty_TheNextFullHourIsTomorrowAtMidnight_AndTheDateFollowsIt()
    {
        var model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 23, 30, 0));

        Assert.Equal(new DateOnly(2026, 10, 15), model.Date);
        Assert.Equal(new TimeOnly(0, 0), model.Start);
    }

    [Fact]
    public void AStartInThePast_IsRefused_ButTheCurrentMinuteIsNot()
    {
        var model = Valid();

        model.Start = new TimeOnly(17, 24);
        Assert.Equal([WhenError.StartInPast], model.ValidateWhen(Now));

        model.Start = new TimeOnly(17, 25);
        Assert.Empty(model.ValidateWhen(Now));
    }

    [Fact]
    public void AnEarlierDay_IsRefused_EvenWhenTheTimeOfDayIsLater()
    {
        var model = Valid();
        model.MoveToDate(new DateOnly(2026, 10, 13));
        model.Start = new TimeOnly(21, 0);

        Assert.Equal([WhenError.StartInPast], model.ValidateWhen(Now));
    }

    [Fact]
    public void MovingTheDate_KeepsTheTimeOfDay_AndTheDuration()
    {
        var model = Valid();
        model.DurationMinutes = 75;

        model.MoveToDate(new DateOnly(2026, 10, 20));

        Assert.Equal(new TimeOnly(18, 0), model.Start);
        Assert.Equal(75, model.DurationMinutes);
        Assert.Equal(new TimeOnly(19, 15), model.EndTime);
    }

    [Fact]
    public void AClassThatRunsPastMidnight_SaysItEndsTheNextDay()
    {
        var model = Valid();
        model.Start = new TimeOnly(23, 30);
        model.DurationMinutes = 90;

        Assert.Equal(new TimeOnly(1, 0), model.EndTime);
        Assert.True(model.EndsNextDay);
        Assert.False(Valid().EndsNextDay);
    }

    [Fact]
    public void TheWeekIsMondayToSunday_AndASundayBelongsToTheWeekThatEndsOnIt()
    {
        var wednesday = EventWizardModel.WeekOf(new DateOnly(2026, 10, 14));
        var sunday = EventWizardModel.WeekOf(new DateOnly(2026, 10, 18));

        Assert.Equal(new DateOnly(2026, 10, 12), wednesday[0]);
        Assert.Equal(new DateOnly(2026, 10, 18), wednesday[6]);
        Assert.Equal(wednesday, sunday);
        Assert.Equal(7, wednesday.Count);
    }

    [Fact]
    public void ADateOutsideTheWeekOfToday_IsAnotherDate()
    {
        var model = Valid();
        Assert.True(model.IsInWeekOf(new DateOnly(2026, 10, 14)));

        model.MoveToDate(new DateOnly(2026, 10, 19));
        Assert.False(model.IsInWeekOf(new DateOnly(2026, 10, 14)));
    }

    // ── D52-G1: the days are picked — weekdays and «До» draw a first set, a tap adds or takes off one day, the rest is the list ──

    [Fact]
    public void UntilSomethingIsTouched_TheClassIsTheOneOnDate_AndNotASeries()
    {
        var model = Valid();

        Assert.Equal([model.Date], model.Days);
        Assert.False(model.IsSeries);
        Assert.False(model.DaysTouched);
    }

    [Fact]
    public void AWeekday_RepeatedForFourWeeks_DrawsEveryOneOfThatWeekdayFromTodayThroughTheEnd()
    {
        var model = Valid();                                   // Wednesday 14 Oct 2026
        var today = model.Date;
        model.ToggleWeekday(DayOfWeek.Wednesday);
        model.SetSpan(EventRepeatSpan.Weeks4);
        model.ApplyDays(today);

        Assert.Equal(
            [new DateOnly(2026, 10, 14), new DateOnly(2026, 10, 21), new DateOnly(2026, 10, 28), new DateOnly(2026, 11, 4), new DateOnly(2026, 11, 11)],
            model.Days);
        Assert.True(model.IsSeries);
        Assert.Equal(model.Days[0], model.Date);
    }

    [Fact]
    public void Once_IsTheFirstChosenWeekdayOnOrAfterToday_NotASeries()
    {
        var model = Valid();                                   // Wednesday
        model.ToggleWeekday(DayOfWeek.Monday);
        model.ToggleWeekday(DayOfWeek.Friday);
        model.ApplyDays(model.Date);

        Assert.Equal([new DateOnly(2026, 10, 16)], model.Days);   // the Friday, before the next Monday
        Assert.False(model.IsSeries);
        Assert.Equal(new DateOnly(2026, 10, 16), model.Date);
    }

    [Fact]
    public void ATap_TakesOffADayTheRuleDrew_AndAddsOneItDidNot_AndANoteOfEachIsKept()
    {
        var model = Valid();
        var today = model.Date;
        model.ToggleWeekday(DayOfWeek.Wednesday);
        model.SetSpan(EventRepeatSpan.Weeks4);

        model.TapDay(new DateOnly(2026, 10, 21), today);       // a Wednesday of the rule: taken off
        model.TapDay(new DateOnly(2026, 10, 17), today);       // a Saturday it did not draw: added
        model.ApplyDays(today);

        Assert.DoesNotContain(new DateOnly(2026, 10, 21), model.Days);
        Assert.Contains(new DateOnly(2026, 10, 17), model.Days);
        Assert.Equal([new DateOnly(2026, 10, 21)], model.RemovedDays);
        Assert.Equal([new DateOnly(2026, 10, 17)], model.AddedDays);

        model.TapDay(new DateOnly(2026, 10, 21), today);       // tapped again: back on
        model.TapDay(new DateOnly(2026, 10, 17), today);       // tapped again: off
        model.ApplyDays(today);

        Assert.Contains(new DateOnly(2026, 10, 21), model.Days);
        Assert.DoesNotContain(new DateOnly(2026, 10, 17), model.Days);
        Assert.Empty(model.RemovedDays);
        Assert.Empty(model.AddedDays);
    }

    [Fact]
    public void TheFirstTap_ReplacesTheDefaultDay_SoOneClassOnFridayIsNotAlsoOneToday()
    {
        var model = Valid();
        var friday = new DateOnly(2026, 10, 16);

        model.TapDay(friday, model.Date);
        model.ApplyDays(model.Date);

        Assert.Equal([friday], model.Days);
        Assert.Equal(friday, model.Date);
    }

    // D52-G1a (owner 22.11) — a weekday pill is lit when a class day falls on that weekday.

    [Fact]
    public void NothingIsLit_UntilSomethingIsTouched_EvenThoughTheDefaultDayIsAClass()
    {
        var model = Valid();                                   // Wednesday 14 Oct 2026

        Assert.Equal([model.Date], model.Days);
        Assert.All(Enum.GetValues<DayOfWeek>(), d => Assert.False(model.IsWeekdayLit(d)));
    }

    [Fact]
    public void ADayTappedInTheCalendar_LightsThePillOfItsWeekday_AndTappingItAgainPutsTheLightOut()
    {
        var model = Valid();
        var today = model.Date;
        model.ToggleWeekday(DayOfWeek.Monday);
        model.ApplyDays(today);                                // Monday 19 Oct
        var saturday = new DateOnly(2026, 10, 17);

        model.TapDay(saturday, today);
        model.ApplyDays(today);

        Assert.True(model.IsWeekdayLit(DayOfWeek.Saturday));
        Assert.True(model.IsWeekdayLit(DayOfWeek.Monday));
        Assert.False(model.IsWeekdayLit(DayOfWeek.Wednesday));

        model.TapDay(saturday, today);
        model.ApplyDays(today);

        Assert.False(model.IsWeekdayLit(DayOfWeek.Saturday));
        Assert.True(model.IsWeekdayLit(DayOfWeek.Monday));
    }

    [Fact]
    public void ALitPill_TakesItsWeekdayOffWhole_TheDaysTheRuleDrewAndTheOnesAddedByHand()
    {
        var model = Valid();
        var today = model.Date;
        model.ToggleWeekday(DayOfWeek.Monday);
        model.SetSpan(EventRepeatSpan.Weeks4);
        model.TapDay(new DateOnly(2026, 10, 26), today);       // a Monday of the rule: taken off
        model.TapDay(new DateOnly(2026, 10, 17), today);       // a Saturday: added by hand
        model.ApplyDays(today);

        model.ToggleWeekday(DayOfWeek.Monday);                 // lit: off, whole
        model.ApplyDays(today);

        Assert.False(model.IsWeekdayLit(DayOfWeek.Monday));
        Assert.DoesNotContain(model.Days, d => d.DayOfWeek == DayOfWeek.Monday);
        Assert.Empty(model.RemovedDays);                       // the Monday that was taken off is not remembered
        Assert.Equal([new DateOnly(2026, 10, 17)], model.Days);
    }

    [Fact]
    public void APillLitByOneHandAddedDay_RemovesThatDayWhenTapped_WhileAnUnlitOneAddsEveryDayOfTheSpan()
    {
        var model = Valid();
        var today = model.Date;
        model.ToggleWeekday(DayOfWeek.Monday);
        model.SetSpan(EventRepeatSpan.Weeks4);
        model.TapDay(new DateOnly(2026, 10, 17), today);       // one Saturday by hand
        model.ApplyDays(today);

        model.ToggleWeekday(DayOfWeek.Saturday);               // lit by that one day: it goes
        model.ApplyDays(today);

        Assert.False(model.IsWeekdayLit(DayOfWeek.Saturday));
        Assert.Empty(model.AddedDays);

        model.ToggleWeekday(DayOfWeek.Saturday);               // unlit: the rule draws every Saturday of the four weeks
        model.ApplyDays(today);

        Assert.True(model.IsWeekdayLit(DayOfWeek.Saturday));
        Assert.Equal(
            [new DateOnly(2026, 10, 17), new DateOnly(2026, 10, 24), new DateOnly(2026, 10, 31), new DateOnly(2026, 11, 7)],
            model.Days.Where(d => d.DayOfWeek == DayOfWeek.Saturday));
    }

    [Fact]
    public void AWeekdayWhoseEveryDayWasTappedOff_LightsAgainOnATap_InsteadOfLeavingADeadPill()
    {
        var model = Valid();
        var today = model.Date;
        model.ToggleWeekday(DayOfWeek.Monday);
        model.SetSpan(EventRepeatSpan.Weeks4);
        model.ApplyDays(today);
        foreach (var monday in model.Days.ToList())
            model.TapDay(monday, today);                       // every Monday of the rule off
        model.TapDay(new DateOnly(2026, 10, 17), today);       // and one Saturday, so the class is not empty
        model.ApplyDays(today);
        Assert.False(model.IsWeekdayLit(DayOfWeek.Monday));

        model.ToggleWeekday(DayOfWeek.Monday);
        model.ApplyDays(today);

        Assert.True(model.IsWeekdayLit(DayOfWeek.Monday));
        Assert.Equal(4, model.Days.Count(d => d.DayOfWeek == DayOfWeek.Monday));
    }

    // A resumed draft keeps the dates, not the weekdays (SetPickedDays): the pills are derived from the dates, so they light for the restored days (#11174 follow-up).
    [Fact]
    public void AResumedDraft_LightsThePillsOfItsRestoredDays_WithNoRuleBehindThem()
    {
        var model = Valid();                                   // Wednesday 14 Oct 2026
        var today = model.Date;

        model.SetPickedDays([new DateOnly(2026, 10, 17), new DateOnly(2026, 10, 19), new DateOnly(2026, 10, 26)], today);   // Sat, Mon, Mon

        Assert.True(model.IsWeekdayLit(DayOfWeek.Saturday));
        Assert.True(model.IsWeekdayLit(DayOfWeek.Monday));
        Assert.False(model.IsWeekdayLit(DayOfWeek.Wednesday));

        model.ToggleWeekday(DayOfWeek.Monday);                 // a lit pill: takes both Mondays off
        model.ApplyDays(today);

        Assert.Equal([new DateOnly(2026, 10, 17)], model.Days);
    }

    [Fact]
    public void TheWeekdaysTheCounterNames_AreTheOnesTheClassDaysFallOn_SoAHandAddedSaturdayIsInThem()
    {
        var model = Valid();
        var today = model.Date;
        model.ToggleWeekday(DayOfWeek.Monday);
        model.ToggleWeekday(DayOfWeek.Wednesday);
        model.SetSpan(EventRepeatSpan.Weeks4);
        model.TapDay(new DateOnly(2026, 10, 17), today);
        model.ApplyDays(today);

        Assert.Equal(
            [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Saturday],
            model.Days.Select(d => d.DayOfWeek).Distinct().OrderBy(d => ((int)d + 6) % 7));
    }

    [Fact]
    public void TappingTheDefaultDayItself_TakesItOff_AndLeavesNoClass()
    {
        var model = Valid();

        model.TapDay(model.Date, model.Date);
        model.ApplyDays(model.Date);

        Assert.Empty(model.Days);
        Assert.Equal([WhenError.NoDay], model.ValidateWhen(Now));
    }

    [Fact]
    public void APastDay_IsNotATap()
    {
        var model = Valid();

        model.TapDay(model.Date.AddDays(-1), model.Date);

        Assert.False(model.DaysTouched);
        Assert.Equal([model.Date], model.Days);
    }

    [Fact]
    public void AnEndDate_IsTheLastDayTapped_AfterDateWasChosen_AndIsIncluded()
    {
        var model = Valid();
        var today = model.Date;                                // Wednesday
        model.ToggleWeekday(DayOfWeek.Wednesday);
        model.SetSpan(EventRepeatSpan.UntilDate);

        Assert.True(model.PickingUntil);
        model.TapDay(new DateOnly(2026, 10, 28), today);       // the tap is the end, not a class day
        model.ApplyDays(today);

        Assert.False(model.PickingUntil);
        Assert.Equal(new DateOnly(2026, 10, 28), model.UntilDate);
        Assert.Equal([new DateOnly(2026, 10, 14), new DateOnly(2026, 10, 21), new DateOnly(2026, 10, 28)], model.Days);
    }

    [Fact]
    public void ThreeMonthsOfEveryWeekday_AreMoreThanASeriesCanHold_AndAreRefused()
    {
        var model = Valid();
        foreach (var day in Enum.GetValues<DayOfWeek>())
            model.ToggleWeekday(day);
        model.SetSpan(EventRepeatSpan.Months3);
        model.ApplyDays(model.Date);

        Assert.True(model.Days.Count > EventWizardModel.MaxSeriesCount);
        Assert.Equal([WhenError.TooManyDays], model.ValidateWhen(Now));
    }

    [Fact]
    public void ThePickedDays_AreSetByHand_ForAModelBuiltWithNoWeekdays()
    {
        var model = Valid();
        var days = new[] { model.Date, model.Date.AddDays(3), model.Date.AddDays(9) };

        model.SetPickedDays(days, model.Date);

        Assert.Equal(days, model.Days);
        Assert.Equal(3, model.StartsLocal.Count);
        Assert.All(model.StartsLocal, s => Assert.Equal(model.Start, TimeOnly.FromDateTime(s)));
        Assert.Empty(model.ValidateWhen(Now));
    }

    [Fact]
    public void ThePastStartAndNoDay_AreBothReported_SoEachMessageSitsUnderItsOwnField()
    {
        var model = Valid();
        model.Start = new TimeOnly(9, 0);
        model.TapDay(model.Date, model.Date);
        model.ApplyDays(model.Date);

        Assert.Equal([WhenError.StartInPast, WhenError.NoDay], model.ValidateWhen(Now));
    }

    // #7317 step 1 «Що за заняття» (slice S1)

    [Fact]
    public void TheDefault_IsAClassWithNoName_AndStep1IsRefusedUntilItIsNamed()
    {
        var model = Valid();

        Assert.Equal(EventType.Class, model.Type);
        Assert.Equal(string.Empty, model.Title);
        Assert.Equal([WhatError.TitleRequired], model.ValidateWhat());

        model.Title = "Ранкова практика";
        Assert.Empty(model.ValidateWhat());
    }

    [Fact]
    public void ANameThatIsOnlyWhitespace_IsNotAName()
    {
        var model = Valid();
        model.Title = "   ";

        Assert.Equal([WhatError.TitleRequired], model.ValidateWhat());
    }

    // The single-part discipline is a PUBLISH-time requirement, not a step-1 leave rule: ValidateWhat never refuses a
    // missing one, so an incomplete class can still be left for the next step and saved as a draft (owner, 2026-10-19).
    [Fact]
    public void ValidateWhat_NeverRefusesAMissingDiscipline()
    {
        var model = Valid();
        model.Title = "Ранкова практика";

        Assert.Equal(string.Empty, model.Discipline);
        Assert.Empty(model.ValidateWhat());
        Assert.DoesNotContain(WhatError.DisciplineRequired, model.ValidateWhat());
    }

    [Fact]
    public void TheType_AndTheOptionalText_AreHeldOnTheModel()
    {
        var model = Valid();
        model.Type = EventType.Masterclass;
        model.Title = "Майстерня дихання";
        model.Description = "Два блоки з перервою.";
        model.BringWhat = "килимок, вода";

        Assert.Equal(EventType.Masterclass, model.Type);
        Assert.Equal("Два блоки з перервою.", model.Description);
        Assert.Equal("килимок, вода", model.BringWhat);
        Assert.Empty(model.ValidateWhat());
    }

    // #7317 step 3 «Де» (slice S3a)

    [Fact]
    public void TheDefault_IsOffline_InTheStudio()
    {
        var model = Valid();

        Assert.Equal(EventFormat.Offline, model.Format);
        Assert.Equal(EventPlace.InStudio, model.Place);
        Assert.True(model.IsOffline);
        Assert.False(model.IsOnline);
        // The default InStudio class needs a hall to leave step 3 — see AnInStudioClass_NeedsAHall.
    }

    [Fact]
    public void AnOffSiteClass_NeedsAnAddress()
    {
        var model = Valid();
        model.Place = EventPlace.Elsewhere;
        Assert.Equal([WhereError.AddressRequired], model.ValidateWhere());

        model.Address = "вул. Хрещатик, 1";
        Assert.Empty(model.ValidateWhere());
    }

    [Fact]
    public void AnOnlineClass_NeedsALink_AndHasNoPlaceToRefuse()
    {
        var model = Valid();
        model.Format = EventFormat.Online;

        Assert.True(model.IsOnline);
        Assert.False(model.IsOffline);
        Assert.Equal([WhereError.LinkRequired], model.ValidateWhere());

        model.MeetingLink = "https://meet.example/abc";
        Assert.Empty(model.ValidateWhere());
    }

    [Fact]
    public void AHybridClass_IsBothOfflineAndOnline_AndCanRefuseForBothReasons()
    {
        var model = Valid();
        model.Format = EventFormat.Hybrid;
        model.Place = EventPlace.Elsewhere;

        Assert.True(model.IsOffline);
        Assert.True(model.IsOnline);
        Assert.Equal([WhereError.AddressRequired, WhereError.LinkRequired], model.ValidateWhere());
    }

    [Fact]
    public void ChangingTheFormat_DropsWhatItNoLongerUses()
    {
        var model = Valid();
        model.Format = EventFormat.Online;
        model.MeetingLink = "https://meet.example/abc";
        model.Address = "вул. Хрещатик, 1";

        model.SetFormat(EventFormat.Offline);
        Assert.Equal(string.Empty, model.MeetingLink); // an offline class keeps no meeting link
        Assert.Equal("вул. Хрещатик, 1", model.Address); // still offline — the address stays

        model.SetFormat(EventFormat.Online);
        Assert.Equal(string.Empty, model.Address); // an online class keeps no off-site address
    }

    [Fact]
    public void ChoosingInTheStudio_DropsTheOffSiteAddress()
    {
        var model = Valid();
        model.Place = EventPlace.Elsewhere;
        model.Address = "вул. Хрещатик, 1";

        model.SetPlace(EventPlace.InStudio);

        Assert.Equal(string.Empty, model.Address);
    }

    [Fact]
    public void AnInStudioClass_NeedsAHall()
    {
        var model = Valid(); // default is Offline + InStudio with no hall chosen
        Assert.Equal([WhereError.HallRequired], model.ValidateWhere());

        model.HallId = Guid.NewGuid();
        Assert.Empty(model.ValidateWhere());
    }

    [Fact]
    public void LeavingTheStudio_DropsTheHall()
    {
        var model = Valid();
        model.HallId = Guid.NewGuid();

        model.SetPlace(EventPlace.Elsewhere);
        Assert.Null(model.HallId); // «Інше місце» has no hall

        model.SetPlace(EventPlace.InStudio);
        model.HallId = Guid.NewGuid();
        model.SetFormat(EventFormat.Online);
        Assert.Null(model.HallId); // an online class has no venue at all
    }

    [Theory]
    [InlineData("tomorrow")]   // no dot — plainly not a link
    [InlineData("two words")]  // a space
    [InlineData("")]
    public void AnOnlineClass_RefusesAMeetingLinkThatIsNotAUrl(string link)
    {
        var model = Valid();
        model.Format = EventFormat.Online;
        model.MeetingLink = link;

        Assert.Equal([WhereError.LinkRequired], model.ValidateWhere());
    }

    [Fact]
    public void AMeetingLink_IsAcceptedWithOrWithoutAScheme()
    {
        var model = Valid();
        model.Format = EventFormat.Online;

        model.MeetingLink = "meet.google.com/abc";
        Assert.Empty(model.ValidateWhere());

        model.MeetingLink = "https://zoom.us/j/123";
        Assert.Empty(model.ValidateWhere());
    }

    // #7317 step 4 «Хто й скільки» (slice S4a)

    [Fact]
    public void SettingTheTypeToIndividual_FixesSeatsAtOne_EvenByDirectAssignment()
    {
        var model = Valid();
        model.Seats = 14;

        model.Type = EventType.Masterclass;
        Assert.Equal(14, model.Seats); // not one-on-one — the count is kept

        model.Type = EventType.Individual; // the setter enforces it, not a method a caller might bypass
        Assert.Equal(1, model.Seats);
    }

    [Fact]
    public void Step4_NeedsATeacher()
    {
        var model = Valid();
        Assert.Contains(WhoError.TeacherRequired, model.ValidateWho());

        model.InstructorId = Guid.NewGuid();
        Assert.DoesNotContain(WhoError.TeacherRequired, model.ValidateWho());
    }

    // #9039 (board EventSeatsBelowBooked) — the domain refuses fewer seats than people booked; the step says it at the field first. Only a CHANGE of the seats is judged, as the domain
    // judges it: a class already over its seats stays editable, and a class being created has nobody booked.
    private static EventWizardModel Opened(int seats, int booked)
    {
        var start = new DateTimeOffset(2026, 10, 16, 16, 0, 0, TimeSpan.Zero);
        var model = EventWizardModel.FromSlot(
            new SlotEditDto(Guid.NewGuid(), "Вечірня віньяса", start, start.AddHours(1), seats, Guid.NewGuid(), "vinyasa", null, "BookingOpen", null, null, Guid.NewGuid()),
            new DateTime(2026, 10, 16, 19, 0, 0), hallCapacity: 20, bookedCount: booked);
        return model;
    }

    [Fact]
    public void Step4_Editing_FewerSeatsThanBooked_IsRefused_AndEqualIsNot()
    {
        var model = Opened(seats: 4, booked: 3);

        model.Seats = 2;
        Assert.Equal([WhoError.SeatsBelowBooked], model.ValidateWho());

        model.Seats = 3;
        Assert.Empty(model.ValidateWho());
    }

    [Fact]
    public void Step4_Editing_SeatsLeftAsTheyWere_AreNotJudged_EvenWhenAlreadyBelowBooked()
    {
        var model = Opened(seats: 2, booked: 3);

        Assert.Empty(model.ValidateWho());
    }

    [Fact]
    public void Step4_ANewClass_HasNobodyBooked_SoNoSeatCountIsBelowIt()
    {
        var model = Valid();
        model.InstructorId = Guid.NewGuid();
        model.Seats = 1;

        Assert.Empty(model.ValidateWho());
    }

    [Fact]
    public void Step4_NeedsAtLeastOneSeat_AndANonNegativePrice()
    {
        var model = Valid();
        model.InstructorId = Guid.NewGuid(); // isolate the seat/price rules from the teacher one
        Assert.Empty(model.ValidateWho()); // default: one seat, free

        model.Seats = 0;
        Assert.Equal([WhoError.SeatsInvalid], model.ValidateWho());

        model.Seats = 1;
        model.Price = -5m;
        Assert.Equal([WhoError.PriceNegative], model.ValidateWho());

        model.Price = 150m; // a priced class is fine, 0 (free) is too
        Assert.Empty(model.ValidateWho());
    }

    [Fact]
    public void SetHall_TrimsSeatsToTheCapacity_ButDoesNotGrowThem()
    {
        var model = Valid();
        model.Seats = 30;

        model.SetHall(Guid.NewGuid(), 14);
        Assert.Equal(14, model.Seats); // trimmed to fit the room
        Assert.Equal(14, model.HallCapacity);

        model.SetHall(Guid.NewGuid(), 50);
        Assert.Equal(14, model.Seats); // a bigger room does not inflate the chosen count
    }

    [Fact]
    public void Step4_RefusesSeatsAboveTheHallCapacity_OnEveryPath()
    {
        // The seat count can only exceed the capacity if a path skipped SetHall (a progress jump past step 4) — the model
        // catches it so the save never sees an over-capacity class.
        var model = Valid();
        model.InstructorId = Guid.NewGuid();
        model.HallCapacity = 10;
        model.Seats = 30;

        Assert.Equal([WhoError.SeatsInvalid], model.ValidateWho());
    }

    [Fact]
    public void ClearingTheHall_DropsItsCapacity_SoAnOnlineClassHasNoCeiling()
    {
        var model = Valid();
        model.InstructorId = Guid.NewGuid();
        model.SetHall(Guid.NewGuid(), 10);

        model.SetFormat(EventFormat.Online);

        Assert.Null(model.HallCapacity);
        model.Seats = 100;
        Assert.Empty(model.ValidateWho()); // online: no hall, no ceiling
    }

    // #7317 E1 — an EXISTING class. The model is built from the edit read; the rules that decide whether the wizard may hold it live here too.
    private static readonly DateTimeOffset SlotStart = new(2026, 10, 20, 9, 0, 0, TimeSpan.Zero);

    private static SlotEditDto Slot(ClassFormat format = ClassFormat.InPerson, Guid? hall = null, string eventType = "Class", long? price = null) => new(
        Guid.NewGuid(), "Ранкова хатха", SlotStart, SlotStart.AddMinutes(75), 12, hall, "hatha", price, "BookingOpen", "Опис", "/media/cover.jpg",
        Guid.NewGuid(), eventType, Format: format);

    // #9040 — «Дублювати»: the settings of the class travel into a NEW class; its day, its cover and everything that marks an edit do not.
    [Fact]
    public void AsCopyOf_CarriesTheSettingsOfTheClass_ButNotItsDayNorAnythingThatMarksAnEdit()
    {
        var kyiv = new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        var hall = Guid.NewGuid();
        var dto = Slot(hall: hall, eventType: "Masterclass", price: 25000) with { InSeries = true, FollowingCount = 3 };
        var now = new DateTimeOffset(2026, 11, 2, 9, 0, 0, TimeSpan.Zero);

        var copy = EventWizardModel.AsCopyOf(dto, kyiv, now, hallCapacity: 20);

        Assert.False(copy.IsEditing);
        Assert.Equal("Ранкова хатха", copy.Title);
        Assert.Equal("Опис", copy.Description);
        Assert.Equal(hall, copy.HallId);
        Assert.Equal(20, copy.HallCapacity);
        Assert.Equal(12, copy.Seats);
        Assert.Equal(250m, copy.Price);
        Assert.Equal(75, copy.DurationMinutes);
        Assert.Equal(EventType.Masterclass, copy.Type);
        Assert.Equal(TimeOnly.FromDateTime(kyiv.ToDisplay(SlotStart).DateTime), copy.Start);
        Assert.Equal(new DateOnly(2026, 11, 2), copy.Date);                               // the class's 12:00 is still ahead on the day the clock is at, never the original's own day
        Assert.Null(copy.CoverImageUrl);
        Assert.Null(copy.OriginalStartLocal);
        Assert.Null(copy.FollowingInSeries);                                              // a copy of one class of a series is one class
        Assert.Equal(0, copy.BookedCount);
    }

    // #9040 — the time of day travels, so a copy opened after that time has passed today lands on tomorrow, not on «Початок уже минув».
    [Fact]
    public void AsCopyOf_WhenTheTimeOfDayHasPassedToday_LandsOnTheNextDay()
    {
        var kyiv = new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        var now = new DateTimeOffset(2026, 11, 2, 15, 0, 0, TimeSpan.Zero);   // 17:00 in Kyiv; the class began at 12:00

        var copy = EventWizardModel.AsCopyOf(Slot(hall: Guid.NewGuid()), kyiv, now, hallCapacity: 20);

        Assert.Equal(new DateOnly(2026, 11, 3), copy.Date);
        Assert.Equal(new TimeOnly(12, 0), copy.Start);
    }

    // #11720 — «Дублювати» of a teacher's own class in a rented hall: the copy is the teacher's own class again (organiser «особисто»), its settings travel, and the hall is taken only when a rental of the person covers the NEW time.
    private static readonly StudioTime Kyiv = new(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
    private static readonly DateTimeOffset CopyNow = new(2026, 11, 2, 9, 0, 0, TimeSpan.Zero);   // the class's 12:00 Kyiv is still ahead on 2 Nov: 10:00-11:15 UTC

    private static SlotEditDto RentedSlot(Guid studio, Guid hall) => Slot(hall: hall, price: 25000) with { Location = "Камерний зал", RentedStudioId = studio, RentedHallId = hall };

    [Fact]
    public void AsCopyOfOwn_OfAClassInARentedHall_TakesTheRentalThatCoversTheNewTime_AndCarriesTheSettings()
    {
        var studio = Guid.NewGuid();
        var hall = Guid.NewGuid();
        var rental = new WizardRental(studio, hall, "Камерний зал", "Простір Дихання", new DateTimeOffset(2026, 11, 2, 8, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 2, 20, 0, 0, TimeSpan.Zero));

        var copy = EventWizardModel.AsCopyOfOwn(RentedSlot(studio, hall), Kyiv, CopyNow, [rental]);

        Assert.True(copy.IsSelf);
        Assert.False(copy.IsEditing);
        Assert.Equal((studio, hall), (copy.RentalStudioId, copy.RentalHallId));
        Assert.Equal(EventPlace.InStudio, copy.Place);                       // «Орендований зал» is the first place of a personal class
        Assert.Null(copy.HallId);                                            // never a hall of a studio roster
        Assert.False(copy.PlaceLocked);                                      // it is a new class: the place stays choosable
        Assert.Equal("Ранкова хатха", copy.Title);
        Assert.Equal(12, copy.Seats);
        Assert.Equal(250m, copy.Price);
        Assert.Equal(75, copy.DurationMinutes);
        Assert.Equal(new DateOnly(2026, 11, 2), copy.Date);
        Assert.Null(copy.OriginalStartLocal);
        Assert.Equal(string.Empty, copy.Address);                            // the hall's name is not an address
    }

    // #12640 — a class of her own held at an address copies to «Інше місце» with that address, free to change (an edit keeps the address editable too, #12684).
    [Fact]
    public void AsCopyOfOwn_OfAClassAtAnAddress_OpensOnElsewhere_WithTheAddress_Unlocked()
    {
        var copy = EventWizardModel.AsCopyOfOwn(Slot(hall: null) with { Location = "  вул. Тестова, 1 " }, Kyiv, CopyNow, []);

        Assert.True(copy.IsSelf);
        Assert.Equal(EventPlace.Elsewhere, copy.Place);
        Assert.Equal("вул. Тестова, 1", copy.Address);
        Assert.False(copy.PlaceLocked);
        Assert.Null(copy.RentalHallId);
        Assert.Null(copy.HallId);
    }

    // The address of an online class is not a place, and a rented hall's name is not an address: neither becomes «Інше місце».
    [Fact]
    public void AsCopyOfOwn_OfAnOnlineClassWithALocation_StaysOnline()
    {
        var copy = EventWizardModel.AsCopyOfOwn(Slot(format: ClassFormat.Online, hall: null) with { Location = "вул. Тестова, 1" }, Kyiv, CopyNow, []);

        Assert.True(copy.IsOnline);
        Assert.Equal(string.Empty, copy.Address);
    }

    [Fact]
    public void AsCopyOfOwn_WhenNoRentalCoversTheNewTime_LeavesTheHallToBeChosenOnWhere()
    {
        var studio = Guid.NewGuid();
        var hall = Guid.NewGuid();
        var thatWasOnlyTheOriginalsDay = new WizardRental(studio, hall, "Камерний зал", "Простір Дихання", new DateTimeOffset(2026, 10, 20, 8, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 10, 20, 20, 0, 0, TimeSpan.Zero));

        var copy = EventWizardModel.AsCopyOfOwn(RentedSlot(studio, hall), Kyiv, CopyNow, [thatWasOnlyTheOriginalsDay]);

        Assert.True(copy.IsSelf);
        Assert.Null(copy.RentalStudioId);
        Assert.Null(copy.RentalHallId);
        Assert.Equal("Ранкова хатха", copy.Title);
    }

    [Fact]
    public void AsCopyOfOwn_NeverTakesARentalOfAnotherHall_EvenWhenItCoversTheTime()
    {
        var studio = Guid.NewGuid();
        var hall = Guid.NewGuid();
        var another = new WizardRental(studio, Guid.NewGuid(), "Інший зал", "Простір Дихання", new DateTimeOffset(2026, 11, 2, 8, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 2, 20, 0, 0, TimeSpan.Zero));

        var copy = EventWizardModel.AsCopyOfOwn(RentedSlot(studio, hall), Kyiv, CopyNow, [another]);

        Assert.Null(copy.RentalHallId);
    }

    [Fact]
    public void AsCopyOfOwn_WhenTheTimeOfDayHasPassedToday_LandsOnTheNextDay_AndAsksTheRentalForThatDay()
    {
        var studio = Guid.NewGuid();
        var hall = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 11, 2, 15, 0, 0, TimeSpan.Zero);   // 17:00 in Kyiv; the class began at 12:00
        var tomorrow = new WizardRental(studio, hall, "Камерний зал", "Простір Дихання", new DateTimeOffset(2026, 11, 3, 8, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 3, 20, 0, 0, TimeSpan.Zero));

        var copy = EventWizardModel.AsCopyOfOwn(RentedSlot(studio, hall), Kyiv, now, [tomorrow]);

        Assert.Equal(new DateOnly(2026, 11, 3), copy.Date);
        Assert.Equal((studio, hall), (copy.RentalStudioId, copy.RentalHallId));
    }

    [Fact]
    public void FromSlot_CarriesEveryFieldTheWizardEdits_AndTheCoverItDoesNot()
    {
        var hall = Guid.NewGuid();
        var dto = Slot(hall: hall, eventType: "Masterclass", price: 25000);
        var local = new DateTime(2026, 10, 20, 12, 0, 0);

        var model = EventWizardModel.FromSlot(dto, local, hallCapacity: 20);

        Assert.True(model.IsEditing);
        Assert.Equal("Ранкова хатха", model.Title);
        Assert.Equal("Опис", model.Description);
        Assert.Equal("hatha", model.Discipline);
        Assert.Equal(EventType.Masterclass, model.Type);
        Assert.Equal(EventFormat.Offline, model.Format);
        Assert.Equal(hall, model.HallId);
        Assert.Equal(20, model.HallCapacity);
        Assert.Equal(dto.InstructorId, model.InstructorId);
        Assert.Equal(12, model.Seats);
        Assert.Equal(250m, model.Price);
        Assert.Equal(new DateOnly(2026, 10, 20), model.Date);
        Assert.Equal(new TimeOnly(12, 0), model.Start);
        Assert.Equal(75, model.DurationMinutes);
        Assert.Equal("/media/cover.jpg", model.CoverImageUrl);
        Assert.False(model.IsSeries);
    }

    [Fact]
    public void FromSlot_AnOnlineClass_HoldsNoHall_AndTheFormatItWasCreatedWith()
    {
        var model = EventWizardModel.FromSlot(Slot(ClassFormat.Online, hall: Guid.NewGuid()), new DateTime(2026, 10, 20, 12, 0, 0), hallCapacity: 20);

        Assert.Equal(EventFormat.Online, model.Format);
        Assert.Null(model.HallId);
        Assert.Null(model.HallCapacity);
        Assert.Equal(string.Empty, model.MeetingLink);
    }

    // #10828 layer 7f — a hall-less in-person class opens in the wizard too. Its stored address is shown and can be changed (#12684);
    // with no address it stays «У просторі» and «Де» asks for a hall before it saves.
    [Fact]
    public void FromSlot_AHallLessClassWithAnAddress_ShowsTheAddress_AndSendsOnlyAChangedOne()
    {
        var model = EventWizardModel.FromSlot(Slot(ClassFormat.InPerson, hall: null) with { Location = " вул. Січових Стрільців, 1 " }, new DateTime(2027, 10, 20, 12, 0, 0), hallCapacity: null);

        Assert.Equal(EventPlace.Elsewhere, model.Place);
        Assert.Equal("вул. Січових Стрільців, 1", model.Address);
        Assert.False(model.PlaceLocked);
        Assert.Empty(model.ValidateWhere());
        Assert.Null(model.AddressForSave);

        model.Address = " вул. Нова, 2 ";

        Assert.Equal("вул. Нова, 2", model.AddressForSave);
    }

    [Fact]
    public void FromSlot_AHallLessClassWithNoAddress_AsksForAHall()
    {
        var model = EventWizardModel.FromSlot(Slot(ClassFormat.InPerson, hall: null), new DateTime(2027, 10, 20, 12, 0, 0), hallCapacity: null);

        Assert.Equal(EventPlace.InStudio, model.Place);
        Assert.False(model.PlaceLocked);
        Assert.Equal([WhereError.HallRequired], model.ValidateWhere());
    }

    [Theory]
    [InlineData(ClassFormat.InPerson, true)]
    [InlineData(ClassFormat.Online, false)]
    public void FromSlot_AClassWithAHallOrOnline_LocksNoPlace_EvenWithAStoredAddress(ClassFormat format, bool hasHall)
    {
        var model = EventWizardModel.FromSlot(Slot(format, hasHall ? Guid.NewGuid() : null) with { Location = "вул. Січових Стрільців, 1" }, new DateTime(2027, 10, 20, 12, 0, 0), hallCapacity: 20);

        Assert.False(model.PlaceLocked);
        Assert.Equal(EventPlace.InStudio, model.Place);
    }

    [Fact]
    public void FromSlot_ASeriesClass_KnowsHowManyLaterOnesFollow_AndAPlainClassKnowsNoSeries()
    {
        var local = new DateTime(2027, 10, 30, 18, 0, 0);
        var inSeries = EventWizardModel.FromSlot(Slot(ClassFormat.InPerson, Guid.NewGuid(), "Series") with { InSeries = true, FollowingCount = 3 }, local, hallCapacity: 20);
        var last = EventWizardModel.FromSlot(Slot(ClassFormat.InPerson, Guid.NewGuid(), "Series") with { InSeries = true, FollowingCount = 0 }, local, hallCapacity: 20);
        var plain = EventWizardModel.FromSlot(Slot(ClassFormat.InPerson, Guid.NewGuid(), "Class"), local, hallCapacity: 20);

        Assert.True(inSeries.InSeries);
        Assert.Equal(3, inSeries.FollowingInSeries);
        Assert.True(last.InSeries);
        Assert.Equal(0, last.FollowingInSeries);
        Assert.False(plain.InSeries);
        Assert.Null(plain.FollowingInSeries);
        Assert.Equal(EventType.Class, inSeries.Type);   // «Series» is not a wizard type: it is shown, not chosen
    }

    [Fact]
    public void AnExistingOnlineClass_IsNotRefusedForLackingALink_ItsLinkIsNotHeldHere()
    {
        var model = EventWizardModel.FromSlot(Slot(ClassFormat.Online), new DateTime(2026, 10, 20, 12, 0, 0), hallCapacity: null);

        Assert.Empty(model.ValidateWhere());
    }

    [Fact]
    public void ANewOnlineClass_StillNeedsALink()
    {
        var model = Valid();
        model.SetFormat(EventFormat.Online);

        Assert.Contains(WhereError.LinkRequired, model.ValidateWhere());
    }

    [Fact]
    public void AClassThatHasBegun_IsNotInThePast_WhileItsStartIsUnmoved_ButMovingItToAnotherPastTimeIs()
    {
        var local = new DateTime(2026, 10, 14, 9, 0, 0);
        var model = EventWizardModel.FromSlot(Slot(), local, hallCapacity: null);

        Assert.Empty(model.ValidateWhen(Now));

        model.Start = new TimeOnly(10, 0);

        Assert.Contains(WhenError.StartInPast, model.ValidateWhen(Now));
    }

    // An untouched price goes back exactly as it was stored: «free» is null for some paths and 0 for others, and the update calls any other value a change.
    [Theory]
    [InlineData(null, null, null)]       // stored null, untouched → null
    [InlineData(0L, null, 0L)]           // stored 0, untouched → 0 (not a silent null)
    [InlineData(15000L, null, 15000L)]   // stored 150 UAH, untouched → the same kopecks
    [InlineData(15000L, 200, 20000L)]    // changed → the new value
    [InlineData(15000L, 0, null)]        // changed to free → null
    [InlineData(null, 80, 8000L)]        // priced from free
    public void PriceKopecksForSave_SendsTheStoredValueWhileThePriceIsUntouched(long? stored, int? newPriceUah, long? expected)
    {
        var dto = Slot(price: stored);
        var model = EventWizardModel.FromSlot(dto, new DateTime(2026, 10, 20, 12, 0, 0), hallCapacity: null);

        if (newPriceUah is { } uah)
            model.Price = uah;

        Assert.Equal(expected, model.PriceKopecksForSave());
    }

    [Fact]
    public void PriceKopecksForSave_ForANewClass_IsTheUahValueInKopecks_AndFreeIsNull()
    {
        var model = Valid();
        Assert.Null(model.PriceKopecksForSave());

        model.Price = 350m;

        Assert.Equal(35000L, model.PriceKopecksForSave());
    }

    // ── #7431: the organiser «особисто» ──

    // A personal class has no studio: its hall, its studio instructor and the studio's seat ceiling go. It starts as a RENTED hall (the board's first tab), none chosen yet.
    [Fact]
    public void ChoosingInPerson_LeavesTheStudio_NoHall_NoInstructor_AndStartsAsARentedHallWithNoneChosen()
    {
        var model = Valid();
        model.SetPlace(EventPlace.InStudio);
        model.SetHall(Guid.NewGuid(), 12);
        model.InstructorId = Guid.NewGuid();

        model.SetOrganiser(EventOrganiser.Self);

        Assert.True(model.IsSelf);
        Assert.Equal(EventPlace.InStudio, model.Place);      // «Орендований зал»
        Assert.Null(model.HallId);
        Assert.Null(model.HallCapacity);
        Assert.Null(model.InstructorId);
        Assert.Null(model.RentalHallId);
    }

    [Fact]
    public void ThePersonLeadsHerOwnClass_SoStep4AsksNoTeacher_WhereTheStudioStillDoes()
    {
        var studio = Valid();
        studio.InstructorId = null;
        var personal = Valid();
        personal.SetOrganiser(EventOrganiser.Self);

        Assert.Contains(WhoError.TeacherRequired, studio.ValidateWho());
        Assert.DoesNotContain(WhoError.TeacherRequired, personal.ValidateWho());
    }

    [Fact]
    public void APersonalClassInARentedHall_NeedsARental_NotAStudioHall()
    {
        var model = Valid();
        model.SetOrganiser(EventOrganiser.Self);

        Assert.Contains(WhereError.HallRequired, model.ValidateWhere());

        model.SetRental(Guid.NewGuid(), Guid.NewGuid());
        Assert.Empty(model.ValidateWhere());
    }

    [Fact]
    public void APersonalClassElsewhere_NeedsAnAddress_AndHoldsNoRental()
    {
        var model = Valid();
        model.SetOrganiser(EventOrganiser.Self);
        model.SetRental(Guid.NewGuid(), Guid.NewGuid());

        model.SetPlace(EventPlace.Elsewhere);

        Assert.Null(model.RentalHallId);                       // the rental goes with the place
        Assert.Contains(WhereError.AddressRequired, model.ValidateWhere());
        Assert.DoesNotContain(WhereError.HallRequired, model.ValidateWhere());

        model.Address = "вул. Тестова, 1";
        Assert.Empty(model.ValidateWhere());
    }

    [Fact]
    public void TheDefaultOrganiser_IsTheStudiosOwnSpace_AndChoosingItAgainChangesNothing()
    {
        var model = Valid();
        model.SetPlace(EventPlace.InStudio);
        model.SetHall(Guid.NewGuid(), 12);

        Assert.Equal(EventOrganiser.OwnSpace, model.Organiser);
        model.SetOrganiser(EventOrganiser.OwnSpace);

        Assert.NotNull(model.HallId);
        Assert.False(model.IsSelf);
    }

    // Choosing the studio's own space again after «особисто» gives back the studio's roster, not the studio's choices: the hall and the teacher were cleared and are
    // chosen anew, the rental is dropped; nothing is restored behind the person's back (review of #8193).
    [Fact]
    public void ReturningFromInPersonToTheStudio_LeavesNoHallNoTeacherNoRental_ToChooseAnew()
    {
        var model = Valid();
        model.SetPlace(EventPlace.InStudio);
        model.SetHall(Guid.NewGuid(), 12);
        model.InstructorId = Guid.NewGuid();
        model.SetOrganiser(EventOrganiser.Self);
        model.SetRental(Guid.NewGuid(), Guid.NewGuid());

        model.SetOrganiser(EventOrganiser.OwnSpace);

        Assert.False(model.IsSelf);
        Assert.Equal(EventPlace.InStudio, model.Place);
        Assert.Null(model.HallId);
        Assert.Null(model.RentalHallId);
        Assert.Null(model.RentalStudioId);
        Assert.Null(model.InstructorId);
        Assert.Contains(WhoError.TeacherRequired, model.ValidateWho());   // the studio asks for a teacher again
        Assert.Contains(WhereError.HallRequired, model.ValidateWhere());  // and for a hall
    }

    // ── #7431 payment terms of a personal class (board EventPayTerms, D21-P1/P2) ──

    [Fact]
    public void ThePersonalDefault_IsPayOnSite_WithNoFirstClassOffer()
    {
        var model = Valid();
        model.SetOrganiser(EventOrganiser.Self);

        Assert.Equal(new PaymentTerms(PaymentTiming.OnSite, TrialOfferKind.None, 0), model.TermsForSave());
    }

    [Theory]
    [InlineData(EventTrial.Free, TrialOfferKind.Free, 0)]
    [InlineData(EventTrial.Half, TrialOfferKind.Percent, 50)]
    [InlineData(EventTrial.Full, TrialOfferKind.None, 0)]
    public void EachQuickChoice_BecomesTheOneTrialOfferTheSlotStores(EventTrial choice, TrialOfferKind kind, byte percent)
    {
        var model = Valid();
        model.SetOrganiser(EventOrganiser.Self);
        model.Price = 350m;
        model.PayTiming = PaymentTiming.Prepay;
        model.Trial = choice;

        Assert.Equal(new PaymentTerms(PaymentTiming.Prepay, kind, percent), model.TermsForSave());
    }

    // A free class takes no offer whatever the control last said, and a hidden «Своя» does not hold step 4 (owner 2026-10-21, item 11).
    [Fact]
    public void AFreeClass_SavesNoTrialOffer_AndAHiddenCustomDoesNotBlockStep4()
    {
        var model = Valid();
        model.SetOrganiser(EventOrganiser.Self);
        model.Price = 0m;
        model.Trial = EventTrial.Custom;

        Assert.Equal(TrialOfferKind.None, model.TermsForSave()!.Value.Trial().Kind);
        Assert.DoesNotContain(WhoError.TrialPercentInvalid, model.ValidateWho());
    }

    [Fact]
    public void Custom_IsTheTypedPercent_AndNeedsOneFrom1To99BeforeStep4IsLeft()
    {
        var model = Valid();
        model.SetOrganiser(EventOrganiser.Self);
        model.Price = 350m;
        model.Trial = EventTrial.Custom;

        Assert.Contains(WhoError.TrialPercentInvalid, model.ValidateWho());   // nothing typed yet
        foreach (var bad in new int?[] { 0, 100, -5 })
        {
            model.CustomTrialPercent = bad;
            Assert.Contains(WhoError.TrialPercentInvalid, model.ValidateWho());
        }

        model.CustomTrialPercent = 30;
        Assert.DoesNotContain(WhoError.TrialPercentInvalid, model.ValidateWho());
        Assert.Equal(new PaymentTerms(PaymentTiming.OnSite, TrialOfferKind.Percent, 30), model.TermsForSave());
    }

    // The studio's class takes the studio's own rules: nothing the person set on a personal step travels with it, and its step asks nothing about a percent.
    [Fact]
    public void TheStudiosClass_HasNoTermsOfItsOwn_WhateverWasSetBefore()
    {
        var model = Valid();
        model.SetOrganiser(EventOrganiser.Self);
        model.Trial = EventTrial.Custom;
        model.SetOrganiser(EventOrganiser.OwnSpace);

        Assert.Null(model.TermsForSave());
        Assert.DoesNotContain(WhoError.TrialPercentInvalid, model.ValidateWho());
    }

    // #7431 S6b — a class the teacher asks a studio to host (D21-O3, DEC-373): hers, in the studio's hall that the studio assigns, one class in one window.
    [Fact]
    public void AskingAStudio_MakesARequest_WithNoHallRosterOrSeries()
    {
        var model = Valid();
        model.SetHall(Guid.NewGuid(), 14);
        model.SetPickedDays([model.Date, model.Date.AddDays(7)], model.Date);
        var studio = Guid.NewGuid();

        model.SetRequestedStudio(studio, "Йога-лофт «Тиша»");

        Assert.True(model.IsRequest);
        Assert.True(model.IsPersonal);
        Assert.False(model.IsSelf);
        Assert.Equal(studio, model.RequestedStudioId);
        Assert.Null(model.HallId);
        Assert.Null(model.InstructorId);
        Assert.False(model.IsSeries);
    }

    [Fact]
    public void ARequestNeedsNeitherAHallNorATeacher_ToLeaveItsSteps()
    {
        var model = Valid();
        model.SetRequestedStudio(Guid.NewGuid(), "Студія");

        Assert.DoesNotContain(WhereError.HallRequired, model.ValidateWhere());
        Assert.DoesNotContain(WhoError.TeacherRequired, model.ValidateWho());
        Assert.NotNull(model.TermsForSave());
    }

    [Fact]
    public void LeavingTheRequest_ForgetsTheStudio()
    {
        var model = Valid();
        model.SetRequestedStudio(Guid.NewGuid(), "Студія");

        model.SetOrganiser(EventOrganiser.Self);

        Assert.False(model.IsRequest);
        Assert.Null(model.RequestedStudioId);
        Assert.Equal(string.Empty, model.RequestedStudioName);
    }

    // #8266 c — a draft of a request, reopened: the wizard's state for it and the step it opens on.
    private static HostingRequestDraftDetail StoredDraft(
        DateTimeOffset? start = null, int? seats = 10, string? discipline = "Hatha", PaymentTerms? terms = null, ClassFormat format = ClassFormat.InPerson, long? price = 35000)
    {
        var at = start ?? new DateTimeOffset(2026, 11, 4, 17, 0, 0, TimeSpan.Zero);
        return new HostingRequestDraftDetail(
            Guid.NewGuid(), Guid.NewGuid(), "Йога-лофт «Тиша»", "Вечірня віньяса", at, at.AddMinutes(75), seats, discipline, price, "Опис", format,
            format == ClassFormat.Online ? "https://meet.example.com/room" : null, terms ?? PaymentTerms.Default);
    }

    private static (EventWizardModel Model, int Step) Reopen(HostingRequestDraftDetail draft, bool timed = true) =>
        EventWizardModel.FromRequestDraft(
            draft, new DateTime(2026, 10, 25, 12, 0, 0),
            timed ? new DateTime(2026, 11, 4, 19, 0, 0) : null, timed ? new DateTime(2026, 11, 4, 20, 15, 0) : null);

    [Fact]
    public void ReopenedRequestDraft_IsARequestToTheStudioItNames_FilledFromTheDraft()
    {
        var draft = StoredDraft();

        var (model, step) = Reopen(draft);

        Assert.True(model.IsRequest);
        Assert.Equal(draft.StudioTenantId, model.RequestedStudioId);
        Assert.Equal("Йога-лофт «Тиша»", model.RequestedStudioName);
        Assert.Equal(("Вечірня віньяса", "Hatha", 10, 350m, "Опис"), (model.Title, model.Discipline, model.Seats, model.Price, model.Description));
        Assert.Equal((new DateOnly(2026, 11, 4), new TimeOnly(19, 0), 75), (model.Date, model.Start, model.DurationMinutes));
        Assert.False(model.IsEditing);
        Assert.Equal(EventWizardModel.ReviewStep, step);
    }

    [Theory]
    [InlineData(null, 10, "Hatha", true, 1)]
    [InlineData("Hatha", 10, "Hatha", false, 2)]
    [InlineData("Hatha", null, "Hatha", true, 4)]
    public void ReopenedRequestDraft_OpensOnTheFirstStepThatLacksSomething(string? discipline, int? seats, string? _, bool timed, int expected)
    {
        var draft = StoredDraft(seats: seats, discipline: discipline);

        var (_, step) = Reopen(draft, timed);

        Assert.Equal(expected, step);
    }

    [Fact]
    public void ReopenedRequestDraft_WithoutATime_DoesNotInventOne_ItKeepsTheDefaultAndOpensOnTheWhenStep()
    {
        var (model, step) = Reopen(StoredDraft(), timed: false);

        Assert.Equal(2, step);
        Assert.Equal(new DateOnly(2026, 10, 25), model.Date);
        Assert.Equal(EventWizardModel.DefaultDurationMinutes, model.DurationMinutes);
    }

    [Theory]
    [InlineData(TrialOfferKind.None, 0, EventTrial.Full, null)]
    [InlineData(TrialOfferKind.Free, 0, EventTrial.Free, null)]
    [InlineData(TrialOfferKind.Percent, 50, EventTrial.Half, null)]
    [InlineData(TrialOfferKind.Percent, 30, EventTrial.Custom, 30)]
    public void ReopenedRequestDraft_ReadsTheTermsBackIntoTheStep4Controls(TrialOfferKind kind, int percent, EventTrial trial, int? custom)
    {
        var terms = new PaymentTerms(PaymentTiming.Prepay, kind, (byte)percent);

        var (model, _) = Reopen(StoredDraft(terms: terms));

        Assert.Equal((PaymentTiming.Prepay, trial, custom), (model.PayTiming, model.Trial, model.CustomTrialPercent));
        // and the round trip is the terms it came from (a free class would carry no offer, hence the price above)
        Assert.Equal(terms, model.TermsForSave());
    }

    [Fact]
    public void ReopenedRequestDraft_AnOnlineDraft_KeepsItsFormatAndLink()
    {
        var (model, _) = Reopen(StoredDraft(format: ClassFormat.Online));

        Assert.Equal(EventFormat.Online, model.Format);
        Assert.Equal("https://meet.example.com/room", model.MeetingLink);
    }

    // #10112 — a class of a teacher without a studio opens on the overview: she organises it herself, and the address it was created with can be changed (#12684).
    [Fact]
    public void FromVenuelessSlot_IsTheTeachersOwn_WithTheAddressItWasCreatedWith_Editable()
    {
        var dto = Slot(hall: null) with { Location = "  вул. Хрещатик, 1  " };

        var model = EventWizardModel.FromVenuelessSlot(dto, new DateTime(2026, 10, 20, 12, 0, 0));

        Assert.True(model.IsEditing);
        Assert.True(model.IsSelf);
        Assert.Equal(EventPlace.Elsewhere, model.Place);
        Assert.Equal("вул. Хрещатик, 1", model.Address);
        Assert.False(model.PlaceLocked);
        Assert.Null(model.AddressForSave);
        Assert.Null(model.HallId);
        Assert.Null(model.InstructorId);
        Assert.Equal(12, model.Seats);
    }

    [Fact]
    public void FromVenuelessSlot_AnOnlineClass_HasNoAddressToLock()
    {
        var model = EventWizardModel.FromVenuelessSlot(Slot(ClassFormat.Online) with { Location = "somewhere" }, new DateTime(2026, 10, 20, 12, 0, 0));

        Assert.True(model.IsSelf);
        Assert.False(model.PlaceLocked);
        Assert.Equal(string.Empty, model.Address);
    }

    // #11698 — a class in a rented hall (or a draft that plans one) keeps the hall: the «Де» row is locked, names it, and the wizard asks for no other place.
    [Fact]
    public void FromVenuelessSlot_AClassInARentedHall_LocksTheHall_AndAsksForNoOtherPlace()
    {
        var studio = Guid.NewGuid();
        var hall = Guid.NewGuid();
        var dto = Slot(hall: hall) with { Location = "Камерний зал", RentedStudioId = studio, RentedHallId = hall };

        var model = EventWizardModel.FromVenuelessSlot(dto, new DateTime(2026, 10, 20, 12, 0, 0), rentedPlaceName: "Камерний зал · Простір Дихання");

        Assert.True(model.IsSelf);
        Assert.True(model.PlaceLocked);
        Assert.Equal(EventPlace.InStudio, model.Place);
        Assert.Equal((studio, hall), (model.RentalStudioId, model.RentalHallId));
        Assert.Equal("Камерний зал · Простір Дихання", model.LockedPlaceName);
        Assert.Empty(model.ValidateWhere());
    }

    [Fact]
    public void FromSlot_NeverLocksThePlace()
    {
        Assert.False(EventWizardModel.FromSlot(Slot(hall: Guid.NewGuid()), new DateTime(2026, 10, 20, 12, 0, 0), hallCapacity: 20).PlaceLocked);
    }

    // Zoom Z1 (#10373, DEC-410) — «Zoom» is the third way to give the link of an online class: never the default, never for a series, never together with Meet.
    private static EventWizardModel OnlineWith(ZoomChoice zoom, bool? zoomPicked)
    {
        var model = Valid();
        model.Format = EventFormat.Online;
        model.Zoom = zoom;
        model.ZoomPicked = zoomPicked;
        return model;
    }

    [Theory]
    [InlineData(ZoomChoice.AvailableLicensed)]
    [InlineData(ZoomChoice.AvailableBasic)]
    public void Zoom_IsUsed_OnlyWhenThePersonPicksIt_AndItIsAvailable(ZoomChoice zoom)
    {
        Assert.True(OnlineWith(zoom, zoomPicked: true).UsesZoom);
        Assert.False(OnlineWith(zoom, zoomPicked: null).UsesZoom);
        Assert.False(OnlineWith(zoom, zoomPicked: false).UsesZoom);
    }

    [Theory]
    [InlineData(ZoomChoice.Hidden)]
    [InlineData(ZoomChoice.Unavailable)]
    [InlineData(ZoomChoice.Revoked)]
    public void Zoom_IsNeverUsed_WhenItIsHiddenOrLocked_EvenIfPicked(ZoomChoice zoom)
    {
        Assert.False(OnlineWith(zoom, zoomPicked: true).UsesZoom);
    }

    [Fact]
    public void Zoom_IsNotOfferedForAnOfflineClass_ASeries_OrAnExistingClass()
    {
        var offline = Valid();
        offline.Format = EventFormat.Offline;
        offline.Zoom = ZoomChoice.AvailableLicensed;
        Assert.False(offline.ZoomOffered);

        var hybrid = OnlineWith(ZoomChoice.AvailableLicensed, true);
        hybrid.Format = EventFormat.Hybrid;
        Assert.True(hybrid.ZoomOffered);
    }

    [Fact]
    public void ChoosingZoom_TurnsGoogleMeetOff_AndAZoomClassNeedsNoPastedLink()
    {
        var model = OnlineWith(ZoomChoice.AvailableLicensed, zoomPicked: true);
        model.GoogleMeet = GoogleMeetChoice.Available;

        Assert.False(model.UsesGoogleMeet);
        Assert.True(model.UsesZoom);
        Assert.DoesNotContain(WhereError.LinkRequired, model.ValidateWhere());
    }

    [Fact]
    public void WithoutZoomOrMeet_AnOnlineClassStillNeedsItsPastedLink()
    {
        var model = OnlineWith(ZoomChoice.AvailableLicensed, zoomPicked: false);

        Assert.Contains(WhereError.LinkRequired, model.ValidateWhere());
    }

    [Fact]
    public void WhenTheClassStopsBeingOnline_ThePickIsForgotten()
    {
        var model = OnlineWith(ZoomChoice.AvailableLicensed, zoomPicked: true);

        model.SetFormat(EventFormat.Offline);

        Assert.Null(model.ZoomPicked);
    }

    // #7673 — the switch is the personal class's: a studio's class never carries it, and once a confidential class has a booking the form holds it locked (the handler is the authority).
    [Fact]
    public void Confidential_IsSentOnlyForAPersonalClass()
    {
        var model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));
        model.Confidential = true;

        Assert.False(model.ConfidentialForCreate);
        Assert.Null(model.ConfidentialForEdit);

        model.SetOrganiser(EventOrganiser.Self);

        Assert.True(model.ConfidentialForCreate);
        Assert.True(model.ConfidentialForEdit);
    }

    [Fact]
    public void Confidential_StaysLockedOnceAnEditedClassHasBookings()
    {
        var slot = new SlotEditDto(
            Guid.NewGuid(), "Група", new DateTimeOffset(2030, 1, 7, 10, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 1, 7, 11, 0, 0, TimeSpan.Zero), 10, null, "Yin", null, "BookingOpen",
            Confidential: true);

        Assert.False(EventWizardModel.FromSlot(slot, new DateTime(2030, 1, 7, 10, 0, 0), null, bookedCount: 0).ConfidentialLocked);
        Assert.True(EventWizardModel.FromSlot(slot, new DateTime(2030, 1, 7, 10, 0, 0), null, bookedCount: 1).ConfidentialLocked);
    }

    // #14115 — what is not a whole number is not a count: 0, which the step refuses, never a number the person did not type.
    [Theory]
    [InlineData("30", 30)]
    [InlineData("", 0)]
    [InlineData(null, 0)]
    [InlineData("12.5", 0)]
    [InlineData("-3", -3)]
    public void ParseSeats_TakesAWholeNumberOnly(string? text, int seats) => Assert.Equal(seats, EventWizardModel.ParseSeats(text));

    [Fact]
    public void FitsOneScreen_OnlyWhileTheFormCanShowTheWholeClass()
    {
        EventWizardModel Own(Action<EventWizardModel>? change = null)
        {
            var model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));
            model.SetOrganiser(EventOrganiser.Self);
            model.SetPlace(EventPlace.Elsewhere);
            change?.Invoke(model);
            return model;
        }

        Assert.True(Own().FitsOneScreen);
        Assert.True(Own(m => m.SetFormat(EventFormat.Online)).FitsOneScreen);
        Assert.False(Own(m => m.SetFormat(EventFormat.Hybrid)).FitsOneScreen);
        Assert.False(Own(m => m.SetPlace(EventPlace.InStudio)).FitsOneScreen);
        Assert.False(Own(m => m.SetOrganiser(EventOrganiser.OwnSpace)).FitsOneScreen);
        Assert.False(Own(m => m.Type = EventType.Individual).FitsOneScreen);
    }
}
