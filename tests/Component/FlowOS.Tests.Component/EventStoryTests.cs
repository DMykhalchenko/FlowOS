// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #14115 (boards EventStory, EventStoryText, EventStoryStyle, DeskEventStory) — the picture of the class. What matters is what the script is given to draw.
public sealed class EventStoryTests : FlowOSTestContext
{
    private readonly BunitJSModuleInterop _card;
    private readonly EventStoryModel _model = new()
    {
        Name = "Olena Koval",
        Title = "Guitar for beginners",
        When = ["Wed, 14 October", "19:00–20:00"],
        Place = "The park",
        Price = "350 ₴",
        Book = "Booking",
        Address = "flowos.in.ua/p/olena-koval",
    };

    public EventStoryTests()
    {
        _card = JSInterop.SetupModule($"./js/story-card.js?v={FlowOS.Web.AssetVersion.Current}");
        _card.Mode = JSRuntimeMode.Loose;
        _card.Setup<string>("save", _ => true).SetResult("saved");
        _card.Setup<string>("share", _ => true).SetResult("shared");
    }

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private StoryPicture Drawn => (StoryPicture)_card.Invocations["show"][^1].Arguments[1]!;

    private IRenderedComponent<EventStory> RenderStory(bool desk = false, bool copied = true, Action? done = null) =>
        Render<EventStory>(p => p.Add(x => x.Model, _model).Add(x => x.PhotoOwner, "story-1").Add(x => x.Eyebrow, "Olena Koval · New class").Add(x => x.LinkCopied, copied).Add(x => x.Desk, desk).Add(x => x.OnDone, () => done?.Invoke()));

    private Task PressAsync(IRenderedComponent<EventStory> cut, string label) => cut.InvokeAsync(() => Dock.Current!.Keys!.Single(k => k.Label == label).OnClick.InvokeAsync());

    private static void Tool(IRenderedComponent<EventStory> cut, int index) => cut.FindAll(".est-tools button")[index].Click();

    [Fact]
    public void ItOpensReady_WithTheClassOnIt_AndTwoKeys()
    {
        RenderStory();

        Assert.Equal(["Save", "Share"], Dock.Current!.Keys!.Select(k => k.Label));
        Assert.Equal([DockRoles.StorySave, DockRoles.StoryShare], Dock.Current!.Keys!.Select(k => k.Role));
        Assert.Equal(("Olena Koval", "Guitar for beginners", "The park", "350 ₴", "flowos.in.ua/p/olena-koval"), (Drawn.Name, Drawn.Title, Drawn.Place, Drawn.Price, Drawn.Address));
        Assert.Equal(["Wed, 14 October", "19:00–20:00"], Drawn.When);
        Assert.Equal(("gentle", "#f9f5ee", "middle"), (Drawn.Font, Drawn.Ink, Drawn.Position));
    }

    // The script reads camel-case names; the record goes through the serializer of the JS interop.
    [Fact]
    public void TheScript_GetsTheNamesItReads()
    {
        var sent = JsonSerializer.Serialize(_model.Draw(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var json = JsonDocument.Parse(sent);

        Assert.Equal(["name", "title", "own", "when", "place", "price", "book", "address", "font", "ink", "stops", "photo", "position", "x", "y"], json.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(["at", "colour"], json.RootElement.GetProperty("stops")[0].EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task Text_ChangesTheHeading_AddsALine_AndHidesAPart()
    {
        var cut = RenderStory();
        Tool(cut, 0);

        cut.Find("input[name=est-heading]").Input("Guitar by");
        Assert.Equal(("Guitar by", "Guitar for beginners"), (Drawn.Title, _model.Title));
        cut.Find("input[name=est-heading]").Change("Guitar by the fountain");
        cut.Find("input[name=est-own]").Change("A guitar is waiting for you");
        cut.FindAll(".ftc-chip")[2].Click();

        Assert.Equal(("Guitar by the fountain", "A guitar is waiting for you", null, "The park"), (Drawn.Title, Drawn.Own, Drawn.Price, Drawn.Place));
        Assert.Equal(["true", "true", "false"], cut.FindAll(".ftc-chip").Select(c => c.GetAttribute("aria-checked")));
        Assert.Equal(["Done"], Dock.Current!.Keys!.Select(k => k.Label));

        await PressAsync(cut, "Done");

        Assert.Single(cut.FindAll(".est-tools"));
        Assert.Equal(["Save", "Share"], Dock.Current!.Keys!.Select(k => k.Label));
        Assert.Equal("Guitar by the fountain", Drawn.Title);
    }

    [Fact]
    public void Look_ChangesTheFont_TheColour_AndThePlace()
    {
        var cut = RenderStory();
        Tool(cut, 1);

        cut.FindAll(".est-fonts .seg-item")[2].Click();
        cut.FindAll(".fsw-item")[1].Click();
        cut.FindAll(".seg-item")[5].Click();

        Assert.Equal(("bold", "#e4cd96", "bottom"), (Drawn.Font, Drawn.Ink, Drawn.Position));
        Assert.Equal("true", cut.FindAll(".fsw-item")[1].GetAttribute("aria-checked"));
    }

    [Fact]
    public void Background_GoesRound_AndTheTextStaysReadable()
    {
        var cut = RenderStory();
        var green = Drawn.Stops;

        Tool(cut, 2);
        Assert.Equal(EventStoryModel.ColourOf(StoryInk.Dark), Drawn.Ink);
        Tool(cut, 2);
        Assert.Equal(EventStoryModel.ColourOf(StoryInk.White), Drawn.Ink);
        Tool(cut, 2);

        Assert.Equal(green, Drawn.Stops);
        Assert.Contains("Green background", cut.FindAll(".est-tools button")[2].GetAttribute("aria-label"), StringComparison.Ordinal);
    }

    [Fact]
    public void APhoto_ReplacesTheBackground_ANewOneHasANewName_AndAReadyBackgroundTakesItAway()
    {
        _model.SetBackground(StoryBackground.Light);

        _model.SetPhoto("story-1.1");
        Assert.Equal(("story-1.1", EventStoryModel.ColourOf(StoryInk.White), 1), (_model.Draw().Photo, _model.Draw().Ink, _model.PhotosTaken));

        _model.NextBackground();
        Assert.Null(_model.Draw().Photo);
        Assert.Equal(StoryBackground.Light, _model.Background);
    }

    [Fact]
    public async Task ADraggedText_IsKept_UntilAPlaceIsChosen()
    {
        var cut = RenderStory();

        await cut.InvokeAsync(() => cut.FindComponent<EventStoryPicture>().Instance.TextMoved(100, 640));
        Assert.Equal((100d, 640d), (Drawn.X, Drawn.Y));

        Tool(cut, 1);
        Assert.DoesNotContain(cut.FindAll(".seg-item").Skip(3), b => b.ClassList.Contains("seg-on"));
        cut.FindAll(".seg-item")[3].Click();

        Assert.Equal(("top", null, null), (Drawn.Position, Drawn.X, Drawn.Y));
    }

    [Theory]
    [InlineData("shared", 0)]
    [InlineData("cancelled", 0)]
    [InlineData("unsupported", 1)]
    [InlineData("failed", 1)]
    public async Task Share_SavesThePicture_WhereThereIsNothingToShareWith(string answer, int saves)
    {
        _card.Setup<string>("share", _ => true).SetResult(answer);
        var cut = RenderStory();

        await PressAsync(cut, "Share");

        Assert.Single(_card.Invocations["share"]);
        Assert.Equal(saves, _card.Invocations["save"].Count);
    }

    [Theory]
    [InlineData(true, "already copied")]
    [InlineData(false, "add the booking link")]
    public void TheHint_SaysTheLinkIsCopied_OnlyWhenItIs(bool copied, string expected) =>
        Assert.Contains(expected, RenderStory(copied: copied).Find(".est-hint").TextContent, StringComparison.Ordinal);

    [Fact]
    public async Task OnADesk_EverythingIsInOneColumn_AndDoneGoesBack()
    {
        var closed = 0;
        var cut = RenderStory(desk: true, done: () => closed++);

        Assert.Equal(["Done", "Save"], Dock.Current!.Keys!.Select(k => k.Label));
        Assert.Equal(7, cut.FindAll(".fsw-item").Count);
        Assert.Single(cut.FindAll(".est-own-photo"));
        cut.FindAll(".fsw-item")[6].Click();
        Assert.Equal(EventStoryModel.StopsOf(StoryBackground.Dark), Drawn.Stops);

        await PressAsync(cut, "Done");
        Assert.Equal(1, closed);
    }
}
