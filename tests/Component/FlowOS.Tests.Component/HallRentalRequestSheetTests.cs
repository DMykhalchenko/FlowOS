using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #11641 (board RentRequest) — the studio's sheet of a teacher's request for a hall, opened from «Потребує дії».
public sealed class HallRentalRequestSheetTests : FlowOSTestContext
{
    private static readonly Guid Studio = Guid.NewGuid();
    private static readonly Guid Request = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2099, 10, 14, 15, 0, 0, TimeSpan.Zero);

    private readonly FakeSpaceHallsClient _halls = new() { Detail = new(Request, "Chamber hall", "Maria Bondar", Start, Start.AddMinutes(90), 52_500) };
    private bool _answered;

    private IRenderedComponent<HallRentalRequestSheet> Sheet()
    {
        Services.AddSingleton<ISpaceHallsClient>(_halls);
        return Render<HallRentalRequestSheet>(p => p
            .Add(s => s.StudioTenantId, Studio)
            .Add(s => s.RequestId, Request)
            .Add(s => s.OnAnswered, EventCallback.Factory.Create(this, () => _answered = true)));
    }

    private IReadOnlyList<DockKey> Keys => Services.GetRequiredService<ShellDockState>().Current?.Keys ?? [];

    [Fact]
    public void ItSaysWhoAsks_TheHall_AndTheRent_WithDeclineAndConfirmInTheDock()
    {
        var cut = Sheet();

        Assert.Equal("Maria Bondar", cut.Find(".shs-title").TextContent.Trim());
        Assert.Equal("Chamber hall", cut.Find(".shs-who").TextContent.Trim());
        Assert.Contains("Rent", cut.Markup);
        Assert.Contains("525", cut.Markup);
        Assert.Equal(["Decline", "Confirm"], Keys.Select(k => k.Label));
        Assert.Equal((new TenantId(Studio), Request), _halls.DetailAskedFor);
    }

    // #13164 (board RentRequest).
    [Fact]
    public void ItSaysHowManyClassesTheTeacherHeld_AndLinksTheirPublicPage()
    {
        _halls.Detail = _halls.Detail! with { HeldClasses = 48, ProfileSlug = "maria-bondar" };

        var cut = Sheet();

        Assert.Contains("Held on FlowOS", cut.Markup);
        Assert.Contains("48 classes", cut.Markup);
        Assert.Equal("/p/maria-bondar", cut.Find("a.shs-row--link").GetAttribute("href"));
    }

    // Board RentRequestNoHistory: absent is not «0», and a page that does not answer is not linked.
    [Fact]
    public void ATeacherWithNoHistoryAndNoPage_GetsNeitherRow()
    {
        var cut = Sheet();

        Assert.Contains("525", cut.Markup);
        Assert.DoesNotContain("Held on FlowOS", cut.Markup);
        Assert.Empty(cut.FindAll("a.shs-row--link"));
    }

    // From 768 px the shared dock is not drawn: a sheet without its own panel foot has no «Confirm» on desktop (measured at 1440, #11641).
    [Fact]
    public void ItBringsItsOwnPanelFoot_SoTheKeyIsThereOnDesktop()
    {
        Assert.Single(Sheet().FindComponents<FlowPanelActions>());
    }

    [Fact]
    public async Task Confirm_ConfirmsThisRequest_AndSaysItWasAnswered()
    {
        var cut = Sheet();

        await cut.InvokeAsync(() => Keys.Single(k => k.Label == "Confirm").OnClick.InvokeAsync());

        Assert.Equal(Request, Assert.Single(_halls.Confirmed));
        Assert.True(_answered);
    }

    [Fact]
    public async Task ARefusalOfTheDomain_IsSaidInWords_AndTheSheetStays()
    {
        _halls.ConfirmFailure = new InvalidOperationException("hall_rental.window_taken");
        var cut = Sheet();

        await cut.InvokeAsync(() => Keys.Single(k => k.Label == "Confirm").OnClick.InvokeAsync());

        Assert.NotEmpty(cut.Find("[role='alert']").TextContent.Trim());
        Assert.DoesNotContain("hall_rental.", cut.Markup);
        Assert.False(_answered);
    }

    [Fact]
    public void ARequestThatCanNoLongerBeConfirmed_SaysSo_AndOffersNoKey()
    {
        _halls.Detail = null;

        var cut = Sheet();

        Assert.NotEmpty(cut.Find("[role='status']").TextContent.Trim());
        Assert.Empty(Keys);
    }

    [Fact]
    public async Task Decline_OpensAConfirmationStepOfTheSheet_AndRefusesNothingYet()
    {
        var cut = Sheet();

        await cut.InvokeAsync(() => Keys.Single(k => k.Label == "Decline").OnClick.InvokeAsync());

        Assert.Single(cut.FindComponents<FlowConfirmStep>());
        Assert.Equal("Decline", Assert.Single(Keys).Label);
        Assert.Contains("Decline the request?", cut.Markup);
        Assert.Empty(_halls.Declined);
        Assert.False(_answered);
    }

    [Fact]
    public async Task TheConfirmationStep_RefusesThisRequest_AndSaysItWasAnswered()
    {
        var cut = Sheet();
        await cut.InvokeAsync(() => Keys.Single(k => k.Label == "Decline").OnClick.InvokeAsync());

        await cut.InvokeAsync(() => Keys.Single().OnClick.InvokeAsync());

        Assert.Equal(Request, Assert.Single(_halls.Declined));
        Assert.Empty(_halls.Confirmed);
        Assert.True(_answered);
    }

    [Fact]
    public async Task ARefusalOfTheDomainOnDecline_IsSaidInWords_AndTheStepStays()
    {
        _halls.DeclineFailure = new InvalidOperationException("hall_rental.already_terminal");
        var cut = Sheet();
        await cut.InvokeAsync(() => Keys.Single(k => k.Label == "Decline").OnClick.InvokeAsync());

        await cut.InvokeAsync(() => Keys.Single().OnClick.InvokeAsync());

        Assert.NotEmpty(cut.Find("[role='alert']").TextContent.Trim());
        Assert.DoesNotContain("hall_rental.", cut.Markup);
        Assert.Single(cut.FindComponents<FlowConfirmStep>());
        Assert.False(_answered);
    }
}
