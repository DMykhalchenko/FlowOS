// SPDX-License-Identifier: Apache-2.0
using AngleSharp.Dom;
using Bunit;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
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

    private static IReadOnlyList<IElement> SegItems(IRenderedComponent<EventWizardWhereStep> cut, int group) =>
        [.. cut.FindAll(".seg")[group].QuerySelectorAll(".seg-item")];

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
}
