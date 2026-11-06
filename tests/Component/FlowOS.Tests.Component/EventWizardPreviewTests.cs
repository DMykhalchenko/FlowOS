// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #9483 (boards DeskWizard, DeskWizPay, DeskWizReq): the live card of the class being made. It holds no state: it reads the model as the person types, and what is not chosen yet says so.
public sealed class EventWizardPreviewTests : FlowOSTestContext
{
    private IRenderedComponent<EventWizardPreview> RenderCard(EventWizardModel model, string? organiser = null)
        => Render<EventWizardPreview>(p => p.Add(c => c.Model, model).Add(c => c.OrganiserName, organiser));

    private static EventWizardModel NewModel() => new() { Date = new DateOnly(2026, 11, 4), Start = new TimeOnly(19, 0), DurationMinutes = 75 };

    [Fact]
    public void ABlankClass_SaysWhatIsNotChosenYet()
    {
        var cut = RenderCard(NewModel());

        Assert.Equal("Class name", cut.Find(".ewp-name").TextContent);
        var rows = cut.FindAll(".ewp-row dd").Select(d => d.TextContent).ToArray();
        Assert.Contains("19:00–20:15", rows[0]);
        Assert.Equal("not chosen yet", rows[1]);
        Assert.Equal("not chosen yet", rows[2]);
        Assert.Equal("—", rows[3]);
    }

    [Fact]
    public void TheCard_FollowsTheName_ThePrice_AndTheOrganisersInitials()
    {
        var model = NewModel();
        model.Title = "  Вечірня віньяса ";
        model.Price = 350m;

        var cut = RenderCard(model, organiser: "Простір Дихання");

        Assert.Equal("Вечірня віньяса", cut.Find(".ewp-name").TextContent);
        Assert.Equal("ПД", cut.Find(".ewp-chip").TextContent);
        Assert.Contains("350", cut.FindAll(".ewp-row dd")[3].TextContent);
    }

    [Fact]
    public void AnAddressIsTheWhere_ForAnOffSiteClass()
    {
        var model = NewModel();
        model.Place = EventPlace.Elsewhere;
        model.Address = " Маріїнський парк ";

        var cut = RenderCard(model);

        Assert.Equal("Маріїнський парк", cut.FindAll(".ewp-row dd")[1].TextContent);
    }

    [Fact]
    public void ARequest_NamesTheStudioAsOrganiser_AndIsPricedByItsRules()
    {
        var model = NewModel();
        model.SetRequestedStudio(Guid.NewGuid(), "Йога-лофт Тиша");
        model.Price = 350;

        var cut = RenderCard(model, "Олена Коваль");
        var labels = cut.FindAll(".ewp-row dt").Select(e => e.TextContent).ToArray();
        var values = cut.FindAll(".ewp-row dd").Select(e => e.TextContent).ToArray();

        Assert.Equal(["Organiser", "When", "Where", "Price"], labels);
        Assert.Equal("Йога-лофт Тиша · awaiting confirmation", values[0]);
        Assert.Equal("by the studio's rules", values[3]);
        Assert.Equal("ЙТ", cut.Find(".ewp-chip").TextContent);
    }

    [Fact]
    public void APersonalClass_NamesTheTeacher_AndShowsTheFirstClassPrice()
    {
        var model = NewModel();
        model.SetOrganiser(EventOrganiser.Self);
        model.Price = 350;
        model.Trial = EventTrial.Custom;
        model.CustomTrialPercent = 30;

        var cut = RenderCard(model, "Олена Коваль");
        var values = cut.FindAll(".ewp-row dd").Select(e => e.TextContent).ToArray();

        Assert.Equal("Олена Коваль · in person", values[0]);
        Assert.Contains("350", values[3]);
        Assert.Contains("first", values[3]);
        Assert.Contains("245", values[3]);
        Assert.Equal("ОК", cut.Find(".ewp-chip").TextContent);
    }

    [Fact]
    public void ASpacesClass_KeepsWho_AndNoOrganiserRow()
    {
        var cut = RenderCard(NewModel(), "Простір Дихання");

        Assert.DoesNotContain(cut.FindAll(".ewp-row dt"), e => e.TextContent == "Organiser");
        Assert.Contains(cut.FindAll(".ewp-row dt"), e => e.TextContent == "Who");
    }
}
