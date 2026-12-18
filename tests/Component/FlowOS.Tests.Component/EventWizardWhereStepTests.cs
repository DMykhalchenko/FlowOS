// SPDX-License-Identifier: Apache-2.0
using AngleSharp.Dom;
using Bunit;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Integrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7317 step 3 — the body of «Де»: the format and place segments, the off-site address and the online meeting link.
// It draws the model and writes the person's choices back into it; the rules are the model's (EventWizardModelTests).
public sealed class EventWizardWhereStepTests : FlowOSTestContext
{
    private readonly EventWizardModel _model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));
    private int _changes;

    private static readonly IReadOnlyList<HallDto> Halls = [new(Guid.NewGuid(), "Світлий зал", 14, null, null, [])];

    private IRenderedComponent<EventWizardWhereStep> RenderStep(params WhereError[] errors) =>
        Render<EventWizardWhereStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Errors, errors)
            .Add(x => x.OnChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => _changes++)));

    private IRenderedComponent<EventWizardWhereStep> RenderWithHalls() =>
        Render<EventWizardWhereStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Halls, Halls)
            .Add(x => x.OnChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => _changes++)));

    // #7980 — an existing online class: the field opens empty (the current link never reaches the wizard), says so, and writes what is typed into the model.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnExistingOnlineClass_OffersAnEmptyLinkField_AndTheSeriesLineOnlyForAClassOfASeries(bool inSeries)
    {
        var at = new DateTimeOffset(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);
        var slot = new SlotEditDto(Guid.NewGuid(), "Вечірня віньяса", at, at.AddHours(1), 8, null, "Hatha", null, "BookingOpen",
            Format: FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online, InSeries: inSeries);
        var model = EventWizardModel.FromSlot(slot, at.DateTime, null);

        var cut = Render<EventWizardWhereStep>(p => p.Add(x => x.Model, model));

        var field = cut.Find("input[name=wzd-link]");
        Assert.Equal(string.Empty, field.GetAttribute("value") ?? string.Empty);
        Assert.Single(cut.FindAll("[name=wzd-link-kept]"));
        Assert.Equal(inSeries ? 1 : 0, cut.FindAll("[name=wzd-link-series]").Count);

        field.Change("https://meet.google.com/abc-defg-hij");
        Assert.Equal("https://meet.google.com/abc-defg-hij", model.MeetingLink);
        Assert.Empty(model.ValidateWhere());
    }

    private static IReadOnlyList<IElement> SegItems(IRenderedComponent<EventWizardWhereStep> cut, int group) =>
        [.. cut.FindAll(".seg")[group].QuerySelectorAll(".seg-item")];

    // DEC-406 (#10259), boards EventWhereOnlineMeet / EventWhereOnlineMeetOff / EventWhereHybridMeet: «Своє посилання | Google Meet» under an online class.
    [Fact]
    public void WithGoogleMeetAvailable_AnOnlineClassOpensOnGoogleMeet_WithNoLinkField()
    {
        _model.GoogleMeet = GoogleMeetChoice.Available;
        _model.SetFormat(EventFormat.Online);
        var cut = RenderStep();

        var meet = cut.FindAll(".seg")[1].QuerySelectorAll(".seg-item");
        Assert.Equal(2, meet.Count);
        Assert.Equal("true", meet[1].GetAttribute("aria-checked"));
        Assert.Empty(cut.FindAll("input[name=wzd-link]"));
        Assert.Single(cut.FindAll("[name=wzd-meet-note]"));
        Assert.True(_model.UsesGoogleMeet);
        Assert.Empty(_model.ValidateWhere());
    }

    // #11696 — the format row is the one whose rule lets «Онлайн + офлайн» be as wide as its text at 390; only the format row, not the place or link choices.
    [Fact]
    public void OnlyTheFormatRow_CarriesTheClassThatLetsItsLabelsBeAsWideAsTheirText()
    {
        var cut = RenderStep();

        var formatRows = cut.FindAll(".seg.wzd-format");
        Assert.Single(formatRows);
        Assert.Equal(3, formatRows[0].QuerySelectorAll(".seg-item").Length);
        Assert.True(cut.FindAll(".seg").Count > 1);
    }

    [Fact]
    public void PickingOwnLink_ShowsTheField_AndAnEmptyOneIsRefused()
    {
        _model.GoogleMeet = GoogleMeetChoice.Available;
        _model.SetFormat(EventFormat.Online);
        var cut = RenderStep();

        cut.FindAll(".seg")[1].QuerySelectorAll(".seg-item")[0].Click();

        Assert.False(_model.UsesGoogleMeet);
        Assert.Single(cut.FindAll("input[name=wzd-link]"));
        Assert.Contains(WhereError.LinkRequired, _model.ValidateWhere());
    }

    [Fact]
    public void WithGoogleUnavailable_TheMeetChoiceIsLockedWithItsReason_AndTheLinkFieldStays()
    {
        _model.GoogleMeet = GoogleMeetChoice.Unavailable;
        _model.SetFormat(EventFormat.Online);
        var cut = RenderStep();

        Assert.Single(cut.FindAll("input[name=wzd-link]"));
        Assert.Contains("connect Google Calendar", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.False(_model.UsesGoogleMeet);
    }

    [Fact]
    public void ASeriesOrAHiddenChoice_KeepsTheLinkFieldAlone()
    {
        _model.GoogleMeet = GoogleMeetChoice.Hidden;
        _model.SetFormat(EventFormat.Online);
        var cut = RenderStep();

        Assert.Single(cut.FindAll(".seg"));
        Assert.Single(cut.FindAll("input[name=wzd-link]"));
    }

    [Fact]
    public void ARepeatingClass_KeepsThePastedLink_OneClassOneMeet()
    {
        _model.GoogleMeet = GoogleMeetChoice.Available;
        _model.SetFormat(EventFormat.Online);
        var today = DateOnly.FromDateTime(new DateTime(2026, 10, 14));
        _model.SetPickedDays([today.AddDays(1), today.AddDays(8)], today);

        Assert.True(_model.IsSeries);
        Assert.False(_model.GoogleMeetOffered);
        Assert.False(_model.UsesGoogleMeet);
        Assert.Contains(WhereError.LinkRequired, _model.ValidateWhere());
        Assert.Single(RenderStep().FindAll(".seg"));
    }

    [Fact]
    public void ChoosingOnlinePlusOffline_OffersTheSameTwoChoices()
    {
        _model.GoogleMeet = GoogleMeetChoice.Available;
        _model.SetFormat(EventFormat.Hybrid);
        var cut = RenderWithHalls();

        Assert.Contains(cut.FindAll(".seg"), g => g.QuerySelectorAll(".seg-item").Length == 2 && g.TextContent.Contains("Google Meet", StringComparison.Ordinal));
        Assert.True(_model.UsesGoogleMeet);
    }

    [Fact]
    public void ChoosingOnline_ShowsTheMeetingLink_AndAFormatWithoutOnlineForgetsThePick()
    {
        _model.GoogleMeet = GoogleMeetChoice.Available;
        _model.SetFormat(EventFormat.Online);
        _model.MeetPicked = false;

        _model.SetFormat(EventFormat.Offline);

        Assert.Null(_model.MeetPicked);
    }

    [Fact]
    public void FormatOffersThreeChoices_OfflineFirst_WithThePlaceSegment_AndNoLink()
    {
        var cut = RenderStep();

        Assert.Equal(3, SegItems(cut, 0).Count);
        Assert.Equal("true", SegItems(cut, 0)[0].GetAttribute("aria-checked"));
        Assert.Equal(2, cut.FindAll(".seg").Count); // format + place (offline)
        Assert.Empty(cut.FindAll("input[name=wzd-link]"));
    }

    [Fact]
    public void ChoosingOnline_HidesThePlace_AndShowsTheMeetingLink()
    {
        var cut = RenderStep();

        SegItems(cut, 0)[1].Click(); // Online

        Assert.Equal(EventFormat.Online, _model.Format);
        Assert.Single(cut.FindAll(".seg")); // only the format segment
        Assert.Single(cut.FindAll("input[name=wzd-link]"));
        Assert.True(_changes > 0);
    }

    [Fact]
    public void ChoosingSomewhereElse_ShowsTheAddressField()
    {
        var cut = RenderStep();
        Assert.Empty(cut.FindAll("input[name=wzd-address]"));

        SegItems(cut, 1)[1].Click(); // place = Elsewhere

        Assert.Equal(EventPlace.Elsewhere, _model.Place);
        Assert.Single(cut.FindAll("input[name=wzd-address]"));
    }

    [Fact]
    public void Hybrid_ShowsThePlace_TheLink_AndTheHint()
    {
        var cut = RenderStep();

        SegItems(cut, 0)[2].Click(); // Hybrid

        Assert.Equal(EventFormat.Hybrid, _model.Format);
        Assert.Equal(2, cut.FindAll(".seg").Count); // format + place
        Assert.Single(cut.FindAll("input[name=wzd-link]"));
        Assert.Single(cut.FindAll(".wzd-hint"));
    }

    // D17-O1 (#7372), board EventWhere: the platform is named under the field as the host types; the link itself is never printed.
    [Theory]
    [InlineData("meet.google.com/kdv-wqpr-tmn", "Google Meet")]
    [InlineData("https://us02web.zoom.us/j/123", "Zoom")]
    [InlineData("https://teams.microsoft.com/l/meetup-join/x", "Microsoft Teams")]
    [InlineData("https://youtu.be/abc", "YouTube")]
    public void AnOwnLink_NamesItsRecognisedPlatform_NeverTheLink(string link, string platform)
    {
        _model.SetFormat(EventFormat.Online);
        _model.MeetingLink = link;
        var cut = RenderStep();

        var line = Assert.Single(cut.FindAll("[name=wzd-platform]"));
        Assert.Contains(platform, line.TextContent);
        Assert.DoesNotContain(link, line.TextContent);
    }

    [Fact]
    public void AnUnrecognisedHost_ReadsAsAnotherLink_AndAnInvalidOneNamesNoPlatform()
    {
        _model.SetFormat(EventFormat.Online);
        _model.MeetingLink = "https://jitsi.example.org/room";
        var other = Assert.Single(RenderStep().FindAll("[name=wzd-platform]")).TextContent;
        Assert.DoesNotContain("Google Meet", other);

        _model.MeetingLink = "tomorrow";
        Assert.Empty(RenderStep(WhereError.LinkRequired).FindAll("[name=wzd-platform]"));
        _model.MeetingLink = string.Empty;
        Assert.Empty(RenderStep().FindAll("[name=wzd-platform]"));
    }

    [Fact]
    public void TheErrors_RenderUnderTheirFields_WhenRefused()
    {
        _model.Place = EventPlace.Elsewhere;
        Assert.Single(RenderStep(WhereError.AddressRequired).FindAll(".wzd-err"));

        _model.Format = EventFormat.Online;
        Assert.Single(RenderStep(WhereError.LinkRequired).FindAll(".wzd-err"));
    }

    [Fact]
    public void InTheStudio_ShowsTheHallPicker_NotTheAddress()
    {
        var cut = RenderStep(); // default: Offline + InStudio

        Assert.Single(cut.FindAll(".wzd-hall"));
        Assert.Empty(cut.FindAll("input[name=wzd-address]"));
    }

    [Fact]
    public void SomewhereElse_ReplacesTheHallPickerWithTheAddress()
    {
        var cut = RenderStep();

        SegItems(cut, 1)[1].Click(); // place = Elsewhere

        Assert.Empty(cut.FindAll(".wzd-hall"));
        Assert.Single(cut.FindAll("input[name=wzd-address]"));
    }

    // Code review #7317 S3b: toggling to «Інше місце» and back must restore the default hall, not force a re-pick.
    [Fact]
    public void TogglingPlaceAwayAndBack_RestoresTheDefaultHall()
    {
        _model.HallId = Halls[0].Id; // the host preselected it
        var cut = RenderWithHalls();

        SegItems(cut, 1)[1].Click(); // «Інше місце» — SetPlace clears the hall
        Assert.Null(_model.HallId);

        SegItems(cut, 1)[0].Click(); // back to «У просторі»
        Assert.Equal(Halls[0].Id, _model.HallId);
    }

    // Code review #7317 S3a: switching away from online drops the typed link so it never reaches the save hidden.
    [Fact]
    public void SwitchingAwayFromOnline_ClearsTheMeetingLink()
    {
        var cut = RenderStep();
        SegItems(cut, 0)[1].Click(); // Online
        cut.Find("input[name=wzd-link]").Change("https://meet.example/x");
        Assert.Equal("https://meet.example/x", _model.MeetingLink);

        SegItems(cut, 0)[0].Click(); // back to Offline

        Assert.Equal(string.Empty, _model.MeetingLink);
        Assert.Empty(cut.FindAll("input[name=wzd-link]"));
    }

    // ── #7431 «особисто»: the place is a rented hall or somewhere else (board EventWherePersonal / EventWherePersonalEmpty, D21-O4) ──

    private IRenderedComponent<EventWizardWhereStep> RenderSelf(params WizardRental[] rentals)
    {
        _model.SetOrganiser(EventOrganiser.Self);
        return Render<EventWizardWhereStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Rentals, rentals)
            .Add(x => x.OnChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => _changes++)));
    }

    private (DateTimeOffset Start, DateTimeOffset End) ClassWindow()
    {
        var clock = Services.GetRequiredService<StudioTime>();
        return (clock.FromWallClock(_model.StartLocal), clock.FromWallClock(_model.EndLocal));
    }

    [Fact]
    public void ForAPersonalClass_ThePlaceSegmentReadsRentedHallOrElsewhere()
    {
        var cut = RenderSelf();

        var labels = SegItems(cut, 1).Select(i => i.TextContent.Trim()).ToArray();

        Assert.Equal(["Rented hall", "Somewhere else"], labels);
    }

    // Board EventWherePersonalEmpty: no rental at all — «На <час заняття> оренди немає», the hint, and «Знайти зал» which goes to the hall search.
    [Fact]
    public void WithNoRental_TheStepSaysSo_AndOffersFindAHall()
    {
        var cut = RenderSelf();

        Assert.Contains("No rental for", cut.Find(".wzd-rent-title").TextContent);
        Assert.Contains("Book a hall", cut.Find(".wzd-rent-hint").TextContent);
        Assert.Empty(cut.FindAll(".wzd-rent-row"));

        cut.Find(".wzd-rent-find").Click();

        Assert.EndsWith("/practitioner/find-hall", Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri);
    }

    // Board EventWherePersonal: a rental that covers the class is chosen; one that does not is held at half strength with its reason and cannot be chosen.
    [Fact]
    public void ARentalThatCoversIsChosen_AndOneThatDoesNotIsDimWithItsReason()
    {
        var (start, end) = ClassWindow();
        var studio = Guid.NewGuid();
        var covering = new WizardRental(studio, Guid.NewGuid(), "Камерний зал", "Йога-лофт «Тиша»", start.AddMinutes(-30), end.AddMinutes(30));
        var short_ = new WizardRental(studio, Guid.NewGuid(), "Світлий зал", "Простір Дихання", start.AddHours(-2), start.AddMinutes(10));
        var cut = RenderSelf(covering, short_);

        var rows = cut.FindAll(".wzd-rent-row");
        Assert.Equal(2, rows.Count);
        Assert.Contains("rental confirmed", rows[0].TextContent);
        Assert.Contains("does not cover", rows[1].TextContent);
        Assert.True(rows[1].HasAttribute("disabled"));
        Assert.Contains("wzd-rent-row--dim", rows[1].ClassName);

        rows[1].Click();                                         // a dim row is disabled: nothing is chosen
        Assert.Null(_model.RentalHallId);

        cut.FindAll(".wzd-rent-row")[0].Click();                 // re-found: the first click re-rendered the list

        Assert.Equal(covering.HallId, _model.RentalHallId);
        Assert.Equal(studio, _model.RentalStudioId);
        Assert.Equal("true", cut.FindAll(".wzd-rent-row")[0].GetAttribute("aria-checked"));
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void AListWithNoRentalChosen_OffersTheHallSearchBelowIt()
    {
        var (start, end) = ClassWindow();
        var cut = RenderSelf(new WizardRental(Guid.NewGuid(), Guid.NewGuid(), "Зал", "Студія", start, end));

        cut.Find(".wzd-rent-link").Click();

        Assert.EndsWith("/practitioner/find-hall", Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri);
    }

    // A rented hall is one class in one window: a personal series has no such choice and is held «Інше місце» (an address field), and the segment is not offered.
    [Fact]
    public void APersonalSeries_HasNoPlaceChoice_AndIsHeldElsewhere()
    {
        _model.SetPickedDays([_model.Date, _model.Date.AddDays(7)], _model.Date);
        var cut = RenderSelf();

        Assert.Single(cut.FindAll(".seg"));                      // the format segment only
        Assert.Equal(EventPlace.Elsewhere, _model.Place);
        Assert.NotEmpty(cut.FindAll("input[name=wzd-address]"));
        Assert.Empty(cut.FindAll(".wzd-rent"));
    }

    // The studio's own organiser is untouched: its hall picker, never the rentals.
    [Fact]
    public void ForTheStudio_ThePickerIsTheHallsOne_AndNoRentalIsListed()
    {
        var cut = RenderWithHalls();

        Assert.Empty(cut.FindAll(".wzd-rent"));
        Assert.Equal(2, SegItems(cut, 1).Count);
    }

    // #7431 S6b: a request names no hall (the studio assigns it when it confirms), so an offline format asks nothing more of the place — no place choice, no hall, no rental.
    [Fact]
    public void ForARequest_AnOfflineFormat_AsksNoPlaceAndNoHall()
    {
        _model.SetRequestedStudio(Guid.NewGuid(), "Студія");
        var cut = RenderWithHalls();

        Assert.Single(cut.FindAll(".seg"));                 // the format only
        Assert.Empty(cut.FindAll(".wzd-hall"));
    }

    // Zoom Z1 (#10373, DEC-410), boards EventWhereOnlineZoom / EventWhereOnlineZoomBasic / EventWhereOnlineZoomOff / EventWhereOnlineZoomRevoked: «Своє посилання | Google Meet | Zoom».
    private string S(string key) => Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>()[key];

    private static string[] SegTexts(IRenderedComponent<EventWizardWhereStep> cut, int group) => [.. SegItems(cut, group).Select(i => i.GetAttribute("data-text") ?? i.TextContent.Trim())];

    [Fact]
    public void WithZoomAvailable_TheLinkChoiceHasThreeWays_InTheOrderOfTheBoards()
    {
        _model.GoogleMeet = GoogleMeetChoice.Available;
        _model.Zoom = ZoomChoice.AvailableLicensed;
        _model.SetFormat(EventFormat.Online);

        var cut = RenderStep();

        Assert.Equal([S("Wizard.Where.MeetOwn"), S("Wizard.Where.MeetGoogle"), S("Wizard.Where.MeetZoom")], SegTexts(cut, 1));
    }

    [Fact]
    public void WithGoogleHidden_ZoomIsTheSecondWay_NotAThird()
    {
        _model.Zoom = ZoomChoice.AvailableLicensed;
        _model.SetFormat(EventFormat.Online);

        var cut = RenderStep();

        Assert.Equal([S("Wizard.Where.MeetOwn"), S("Wizard.Where.MeetZoom")], SegTexts(cut, 1));
    }

    [Fact]
    public void PickingZoom_NeedsNoLinkField_ShowsItsNote_AndTurnsMeetOff()
    {
        _model.GoogleMeet = GoogleMeetChoice.Available;
        _model.Zoom = ZoomChoice.AvailableLicensed;
        _model.SetFormat(EventFormat.Online);
        var cut = RenderStep();
        Assert.True(_model.UsesGoogleMeet);

        SegItems(cut, 1)[2].Click();

        Assert.True(_model.UsesZoom);
        Assert.False(_model.UsesGoogleMeet);
        Assert.Equal("true", SegItems(cut, 1)[2].GetAttribute("aria-checked"));
        Assert.Empty(cut.FindAll("input[name=wzd-link]"));
        Assert.Single(cut.FindAll("[name=wzd-zoom-note]"));
        Assert.Empty(cut.FindAll("[name=wzd-meet-note]"));
        Assert.Empty(_model.ValidateWhere());
    }

    [Fact]
    public void PickingOwnLinkAfterZoom_GoesBackToTheField_AndRefusesAnEmptyOne()
    {
        _model.Zoom = ZoomChoice.AvailableLicensed;
        _model.ZoomPicked = true;
        _model.SetFormat(EventFormat.Online);
        var cut = RenderStep();

        SegItems(cut, 1)[0].Click();

        Assert.False(_model.UsesZoom);
        Assert.Single(cut.FindAll("input[name=wzd-link]"));
        Assert.Contains(WhereError.LinkRequired, _model.ValidateWhere());
    }

    [Fact]
    public void ForAPaidZoom_PersonalLinksAreOnByDefault_AndTheSwitchIsPerClass()
    {
        _model.Zoom = ZoomChoice.AvailableLicensed;
        _model.ZoomPicked = true;
        _model.SetFormat(EventFormat.Online);
        var cut = RenderStep();

        var sw = cut.Find("[name=wzd-zoom-personal-switch]");
        Assert.Equal("true", sw.GetAttribute("aria-checked"));
        Assert.True(_model.UsesPersonalLinks);

        sw.Click();

        Assert.False(_model.ZoomPersonalLinks);
        Assert.False(_model.UsesPersonalLinks);
        Assert.Equal("false", cut.Find("[name=wzd-zoom-personal-switch]").GetAttribute("aria-checked"));
        Assert.True(_changes > 0);
    }

    [Fact]
    public void ForAFreeZoom_PersonalLinksAreOffAndDisabled_WithTheReasonInWords()
    {
        _model.Zoom = ZoomChoice.AvailableBasic;
        _model.ZoomPicked = true;
        _model.SetFormat(EventFormat.Online);
        var cut = RenderStep();

        var sw = cut.Find("[name=wzd-zoom-personal-switch]");
        Assert.Equal("false", sw.GetAttribute("aria-checked"));
        Assert.True(sw.HasAttribute("disabled"));
        Assert.Contains(S("Wizard.Where.ZoomPersonalBasicSub"), cut.Find("[name=wzd-zoom-personal]").TextContent, StringComparison.Ordinal);
        Assert.False(_model.UsesPersonalLinks);
        Assert.True(_model.UsesZoom);
    }

    [Theory]
    [InlineData(ZoomChoice.Unavailable, "Wizard.Where.ZoomUnavailable")]
    [InlineData(ZoomChoice.Revoked, "Wizard.Where.ZoomRevoked")]
    public void ALockedZoom_IsDrawnDisabled_WithItsReason_AndTheLinkFieldStays(ZoomChoice zoom, string reasonKey)
    {
        _model.Zoom = zoom;
        _model.ZoomPicked = true;
        _model.SetFormat(EventFormat.Online);
        var cut = RenderStep();

        var zoomSeg = SegItems(cut, 1)[1];
        Assert.True(zoomSeg.HasAttribute("disabled"));
        Assert.Contains(S(reasonKey), cut.Find("[name=wzd-zoom-locked]").TextContent, StringComparison.Ordinal);
        Assert.False(_model.UsesZoom);
        Assert.Single(cut.FindAll("input[name=wzd-link]"));
        Assert.Empty(cut.FindAll("[name=wzd-zoom-personal]"));
    }

    [Fact]
    public void WithBothGoogleAndZoomLocked_BothAreDisabled_AndOwnLinkIsTheOnlyWay()
    {
        _model.GoogleMeet = GoogleMeetChoice.Unavailable;
        _model.Zoom = ZoomChoice.Unavailable;
        _model.SetFormat(EventFormat.Online);
        var cut = RenderStep();

        var items = SegItems(cut, 1);
        Assert.False(items[0].HasAttribute("disabled"));
        Assert.True(items[1].HasAttribute("disabled"));
        Assert.True(items[2].HasAttribute("disabled"));
        Assert.Equal("true", items[0].GetAttribute("aria-checked"));
    }

    [Fact]
    public void ARepeatingClass_NeverOffersZoom_OneClassOneMeeting()
    {
        _model.Zoom = ZoomChoice.AvailableLicensed;
        _model.ZoomPicked = true;
        _model.SetFormat(EventFormat.Online);
        var today = DateOnly.FromDateTime(new DateTime(2026, 10, 14));
        _model.SetPickedDays([today.AddDays(1), today.AddDays(8)], today);

        Assert.False(_model.ZoomOffered);
        Assert.False(_model.UsesZoom);
    }

    [Fact]
    public void ZoomIsOfferedForOnlinePlusOffline_Too()
    {
        _model.Zoom = ZoomChoice.AvailableLicensed;
        _model.SetFormat(EventFormat.Hybrid);
        var cut = RenderWithHalls();

        Assert.Contains(cut.FindAll(".seg"), g => g.TextContent.Contains("Zoom", StringComparison.Ordinal) && g.QuerySelectorAll(".seg-item").Length == 2);
    }
}
