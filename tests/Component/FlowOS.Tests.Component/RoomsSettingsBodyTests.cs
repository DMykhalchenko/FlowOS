using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7063 — «Простір → Приміщення»: the halls as a card grid under one add row, replacing the single link-out row. The
// editor and the create form keep their own routes, so the body lists and links and saves nothing.
public sealed class RoomsSettingsBodyTests : FlowOSTestContext
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly IHostCalendarClient _client = Substitute.For<IHostCalendarClient>();

    public RoomsSettingsBodyTests() => Services.AddSingleton(_client);

    private static HallView Hall(string name, int capacity = 20, string? equipment = null, string? photoUrl = null) =>
        new(Guid.NewGuid(), name, capacity, equipment, photoUrl);

    private void Returns(params HallView[] halls) =>
        _client.GetHallsAsync(_tenant.Value, Arg.Any<CancellationToken>()).Returns(halls);

    private IRenderedComponent<RoomsSettingsBody> RenderBody() =>
        Render<RoomsSettingsBody>(p => p.Add(c => c.Tenant, _tenant));

    [Fact]
    public void AddRow_LinksToTheNewHallForm_EvenWhenThereAreNoHalls()
    {
        Returns();

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".rm-empty")));
        Assert.Equal("/practitioner/venues/new", Assert.Single(cut.FindAll("a.asr")).GetAttribute("href"));
    }

    // One call to action: the venues page's second «Додати приміщення» button under its empty state is not copied.
    [Fact]
    public void EmptyState_AddsNoSecondCallToAction()
    {
        Returns();

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".rm-empty")));
        Assert.Empty(cut.FindAll(".rm-empty a, .rm-empty button"));
        Assert.Empty(cut.FindAll(".rm-card"));
    }

    [Fact]
    public void EachHall_IsOneCard_LinkingToItsOwnEditor()
    {
        var hall = Hall("Main room", capacity: 30, equipment: "Mirrors, mats");
        Returns(hall);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".rm-card")));
        var card = cut.Find(".rm-card");
        Assert.Equal("a", card.TagName.ToLowerInvariant());
        Assert.Equal($"/practitioner/venues?edit={hall.Id}", card.GetAttribute("href"));
        Assert.Contains("Main room", card.TextContent);
        Assert.Contains("30", card.TextContent);
        Assert.Contains("Mirrors, mats", card.TextContent);
    }

    [Fact]
    public void Cards_AreOrderedByName()
    {
        Returns(Hall("Terrace"), Hall("Annex"), Hall("Main room"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".rm-card").Count));
        var names = cut.FindAll(".rm-name").Select(n => n.TextContent).ToList();
        Assert.Equal(["Annex", "Main room", "Terrace"], names);
    }

    // A hall is recognised by its photo — the reason this is a card grid and not line-rows — so a photo-less hall gets a
    // placeholder tile of the same shape rather than a card that is shorter than its neighbours.
    [Fact]
    public void Photo_RendersWhenSet_AndAPlaceholderTileWhenNot()
    {
        Returns(Hall("With photo", photoUrl: "/media/a.jpg"), Hall("Without photo"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".rm-card").Count));
        Assert.Equal("/media/a.jpg", Assert.Single(cut.FindAll("img.rm-photo")).GetAttribute("src"));
        Assert.Single(cut.FindAll(".rm-photo--placeholder"));
    }

    [Fact]
    public void LoadFailure_ShowsRetry_AndDoesNotPretendTheListIsEmpty()
    {
        _client.GetHallsAsync(_tenant.Value, Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("boom"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("Could not load rooms", cut.Markup));
        Assert.Empty(cut.FindAll(".rm-empty"));
    }

    [Fact]
    public void WithoutATenant_NeverQueriesTheClient()
    {
        var cut = Render<RoomsSettingsBody>();

        Assert.Empty(cut.FindAll(".rm-card"));
        _client.DidNotReceiveWithAnyArgs().GetHallsAsync(default, default);
    }
}
