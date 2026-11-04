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
}
