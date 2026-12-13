// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using WidgetGroup = FlowOS.Web.Components.Shared.Settings.BookingWidgetSettings;

namespace FlowOS.Tests.Component;

// #7636 / DEC-342 — «Що показати» and «Вигляд»: the code the owner copies and the preview are drawn from the same two choices (docs/ui/redesign/canvas/WidgetSettings.html).
public sealed class BookingWidgetSettingsScopeTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly string LightHall = Guid.NewGuid().ToString();
    private static readonly string Olena = Guid.NewGuid().ToString();
    private readonly IBookingWidgetSettingsClient _client = Substitute.For<IBookingWidgetSettingsClient>();

    public BookingWidgetSettingsScopeTests() => Services.AddSingleton(_client);

    private IRenderedComponent<WidgetGroup> Render(WidgetPickers? pickers = null)
    {
        var settings = new BookingWidgetSettingsDto(["https://studio.example"], "#495e30", WidgetColour.LightInk, WidgetFirstStep.Discipline);
        _client.GetAsync(Tenant, Arg.Any<CancellationToken>()).Returns(new BookingWidgetSettingsView(
            true, "sintez", settings, Pickers: pickers ?? new WidgetPickers(
                [new WidgetPickOption(LightHall, "Light hall")],
                [new WidgetPickOption(Olena, "Olena Koval")],
                [new WidgetPickOption("Aerial Yoga", "Aerial Yoga"), new WidgetPickOption("R&B \"dance\"", "R&B dance")])));
        var cut = Render<WidgetGroup>(p => p.Add(c => c.Tenant, Tenant));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".bws-skeleton")));
        return cut;
    }

    // «Discipline» is also a key of the first-step row, so a key is looked up inside the group it belongs to.
    private static void Press(IRenderedComponent<WidgetGroup> cut, string text, string group = "What to show") =>
        cut.Find($".seg[aria-label='{group}']").QuerySelectorAll(".seg-item").Single(b => b.TextContent.Trim() == text).Click();

    private static string Snippet(IRenderedComponent<WidgetGroup> cut) => cut.Find(".bws-snippet").TextContent;

    [Fact]
    public void ByDefault_TheButtonShowsEverything_AndTheCodeCarriesNoFilter()
    {
        var cut = Render();

        Assert.Contains("<booking-door studio=\"sintez\"></booking-door>", Snippet(cut));
        Assert.Empty(cut.FindAll("[name=widget-pick]"));
        Assert.Equal("fill", cut.Find(".bws-trigger").GetAttribute("data-variant"));
    }

    [Fact]
    public void PickingAHall_PutsItsIdInTheCode()
    {
        var cut = Render();

        Press(cut, "Hall");
        cut.Find("[name=widget-pick]").Click();

        Assert.Contains($"<booking-door studio=\"sintez\" hall=\"{LightHall}\"></booking-door>", Snippet(cut));
    }

    [Fact]
    public void PickingATeacher_ThenADiscipline_LeavesOnlyTheLastChoiceInTheCode()
    {
        var cut = Render();

        Press(cut, "Teacher");
        cut.Find("[name=widget-pick]").Click();
        Assert.Contains($"teacher=\"{Olena}\"", Snippet(cut));

        Press(cut, "Discipline");
        Assert.DoesNotContain("teacher=", Snippet(cut));
        cut.FindAll("[name=widget-pick]").Single(b => b.TextContent.Trim() == "Aerial Yoga").Click();

        var snippet = Snippet(cut);
        Assert.Contains("discipline=\"Aerial Yoga\"", snippet);
        Assert.DoesNotContain("teacher=", snippet);
    }

    [Fact]
    public void ADisciplineWithQuotesAndAmpersands_IsEscapedInTheAttribute()
    {
        var cut = Render();

        Press(cut, "Discipline");
        cut.FindAll("[name=widget-pick]").Single(b => b.TextContent.Trim() == "R&B dance").Click();

        Assert.Contains("discipline=\"R&amp;B &quot;dance&quot;\"", Snippet(cut));
    }

    [Fact]
    public void TheOutline_ChangesThePreviewAndTheCodeTogether_AndTheFillGoesBack()
    {
        var cut = Render();

        Press(cut, "Outline", "Look");
        Assert.Equal("outline", cut.Find(".bws-trigger").GetAttribute("data-variant"));
        Assert.Contains("variant=\"outline\"", Snippet(cut));

        Press(cut, "Filled", "Look");
        Assert.Equal("fill", cut.Find(".bws-trigger").GetAttribute("data-variant"));
        Assert.DoesNotContain("variant=", Snippet(cut));
    }

    [Fact]
    public void AScopeWithNothingToPickFrom_SaysSo_AndAddsNoAttribute()
    {
        var cut = Render(WidgetPickers.Empty);

        Press(cut, "Hall");

        Assert.NotNull(cut.Find("[data-testid=widget-pick-empty]"));
        Assert.DoesNotContain("hall=", Snippet(cut));
    }
}
