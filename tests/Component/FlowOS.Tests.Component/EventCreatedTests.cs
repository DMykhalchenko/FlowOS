// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #14115 (boards EventCreated, DeskEventCreated) — the message with the booking link after «Створити». What matters is the argument handed to the clipboard and to the share sheet.
public sealed class EventCreatedTests : FlowOSTestContext
{
    private static readonly Guid SlotId = Guid.Parse("7c1e0000-0000-4000-8000-000000000001");

    private readonly BunitJSModuleInterop _share;

    public EventCreatedTests()
    {
        _share = JSInterop.SetupModule($"./js/share.js?v={FlowOS.Web.AssetVersion.Current}");
        _share.Setup<bool>("copyText", _ => true).SetResult(true);
        _share.Setup<string>("shareOrCopy", _ => true).SetResult("shared");
    }

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private static EventWizardModel Class(Action<EventWizardModel>? change = null)
    {
        var model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 19, 0, 0));
        model.SetOrganiser(EventOrganiser.Self);
        model.SetPlace(EventPlace.Elsewhere);
        model.Title = "Guitar for beginners";
        model.Address = "The park";
        model.Price = 350;
        change?.Invoke(model);
        return model;
    }

    private IRenderedComponent<EventCreated> RenderCreated(EventWizardModel? model = null, string? slug = "olena-koval", bool desk = false) =>
        Render<EventCreated>(p => p.Add(x => x.Model, model ?? Class()).Add(x => x.SlotId, SlotId).Add(x => x.PublicSlug, slug).Add(x => x.Desk, desk));

    private Task PressAsync(IRenderedComponent<EventCreated> cut, string label) =>
        cut.InvokeAsync(() => Dock.Current!.Keys!.Single(k => k.Label == label).OnClick.InvokeAsync());

    [Fact]
    public async Task Copy_HandsOverTheWholeMessage_WithTheMarkedBookingLink()
    {
        var cut = RenderCreated();

        await PressAsync(cut, "Copy");

        var text = Assert.IsType<string>(Assert.Single(_share.Invocations["copyText"]).Arguments[0]);
        Assert.StartsWith("Guitar for beginners\n", text, StringComparison.Ordinal);
        Assert.Contains("The park", text, StringComparison.Ordinal);
        Assert.EndsWith($"/events/{SlotId}/book?utm_source=link&utm_medium=flowos", text, StringComparison.Ordinal);
    }

    // A slot in a rented hall carries the hall's tenant, and /events/{id}/book answers NotFound for one: its booking page is the studio's.
    [Fact]
    public async Task AClassInARentedHall_IsBookedOnThePageOfTheHallsStudio()
    {
        var model = Class(m => { m.SetPlace(EventPlace.InStudio); m.SetRental(Guid.NewGuid(), Guid.NewGuid()); });
        var cut = Render<EventCreated>(p => p.Add(x => x.Model, model).Add(x => x.SlotId, SlotId).Add(x => x.Place, "Small hall").Add(x => x.HallStudioSlug, "dykhannia"));

        await PressAsync(cut, "Copy");
        await PressAsync(cut, "Share");

        var copied = (string)Assert.Single(_share.Invocations["copyText"]).Arguments[0]!;
        Assert.Contains("Small hall", copied, StringComparison.Ordinal);
        Assert.EndsWith($"/s/dykhannia/book/{SlotId}?utm_source=link&utm_medium=flowos", copied, StringComparison.Ordinal);
        Assert.EndsWith($"/s/dykhannia/book/{SlotId}?utm_source=link&utm_medium=flowos", (string)Assert.Single(_share.Invocations["shareOrCopy"]).Arguments[0]!, StringComparison.Ordinal);
        Assert.Contains("/s/dykhannia/book/7c1e…", cut.Find("[data-testid=created-message]").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("/events/", cut.Markup, StringComparison.Ordinal);

        cut.Find("button.ecr-story").Click();
        Assert.EndsWith($"/s/dykhannia/book/{SlotId}?utm_source=story&utm_medium=flowos", (string)_share.Invocations["copyText"][^1].Arguments[0]!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Share_GivesTheSameLink_Once()
    {
        var cut = RenderCreated();

        await PressAsync(cut, "Share");

        var args = Assert.Single(_share.Invocations["shareOrCopy"]).Arguments;
        Assert.EndsWith($"/events/{SlotId}/book?utm_source=link&utm_medium=flowos", (string)args[0]!, StringComparison.Ordinal);
        Assert.DoesNotContain("/book", (string)args[2]!, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePageRow_CopiesTheProfileLink_MarkedInstagram()
    {
        var cut = RenderCreated();

        cut.Find(".ecr-page-copy").Click();

        Assert.EndsWith("/p/olena-koval?utm_source=instagram&utm_medium=flowos", (string)Assert.Single(_share.Invocations["copyText"]).Arguments[0]!, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutAPublicPage_ThereIsNoPageRow()
    {
        var cut = RenderCreated(slug: null);

        Assert.Empty(cut.FindAll(".ecr-page"));
        Assert.Single(cut.FindAll("[data-testid=created-message]"));
    }

    // R2 — neither the audience nor the switch itself leaves with the message.
    [Fact]
    public void AConfidentialClass_SaysNothingAboutWhoItIsFor()
    {
        var open = RenderCreated();
        var said = open.Find("[data-testid=created-message]").TextContent;
        var cut = RenderCreated(Class(m => m.Confidential = true));

        Assert.Equal(said, cut.Find("[data-testid=created-message]").TextContent);
    }

    [Fact]
    public async Task AnOnlineClass_NeverGivesItsMeetingLinkAway()
    {
        var cut = RenderCreated(Class(m => { m.SetFormat(EventFormat.Online); m.MeetingLink = "https://meet.example.com/room"; }));

        await PressAsync(cut, "Copy");

        Assert.DoesNotContain("meet.example.com", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("meet.example.com", (string)Assert.Single(_share.Invocations["copyText"]).Arguments[0]!, StringComparison.Ordinal);
    }

    // The sticker needs the link, so it is on the clipboard before the picture is shown — with a mark of its own.
    [Fact]
    public void TheStoryRow_CopiesTheLinkMarkedStory_AndOpensThePicture()
    {
        var cut = RenderCreated();

        cut.Find("button.ecr-story").Click();

        Assert.EndsWith($"/events/{SlotId}/book?utm_source=story&utm_medium=flowos", (string)Assert.Single(_share.Invocations["copyText"]).Arguments[0]!, StringComparison.Ordinal);
        Assert.True(cut.FindComponent<EventStory>().Instance.LinkCopied);
        var picture = cut.FindComponent<EventStory>().Instance.Model.Draw();
        Assert.Equal(("Guitar for beginners", "The park"), (picture.Title, picture.Place));
        Assert.EndsWith("/p/olena-koval", picture.Address, StringComparison.Ordinal);
        Assert.DoesNotContain("utm_", picture.Address, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatSheChanged_IsThereWhenSheComesBack()
    {
        var cut = RenderCreated(desk: true);
        cut.Find("button.ecr-story").Click();
        cut.Find("input[name=est-own]").Change("A guitar is waiting for you");

        await PressAsync(cut, "Done");

        Assert.Equal("A guitar is waiting for you", cut.FindComponent<EventStoryPicture>().Instance.Picture.Own);
        Assert.Single(cut.FindAll("[data-testid=created-message]"));
        Assert.Equal(["Done", "Copy"], Dock.Current!.Keys!.Select(k => k.Label));
    }

    // R2, and the meeting link: neither is on a picture that anybody may forward.
    [Fact]
    public void ThePicture_NamesNoAudience_AndNoMeetingLink()
    {
        StoryPicture Of(EventWizardModel model) => RenderCreated(model).FindComponent<EventStoryPicture>().Instance.Picture;

        Assert.Equal(Of(Class()).ToString(), Of(Class(m => m.Confidential = true)).ToString());
        var online = System.Text.Json.JsonSerializer.Serialize(Of(Class(m => { m.SetFormat(EventFormat.Online); m.MeetingLink = "https://meet.example.com/room"; })));
        Assert.DoesNotContain("meet.example.com", online, StringComparison.Ordinal);
    }

    [Fact]
    public void OnADesk_ItIsThePageWithTheCard_AndTwoKeys()
    {
        var cut = RenderCreated(desk: true);

        Assert.Single(cut.FindComponents<EventWizardPreview>());
        Assert.Equal(["Done", "Copy"], Dock.Current!.Keys!.Select(k => k.Label));
    }
}
