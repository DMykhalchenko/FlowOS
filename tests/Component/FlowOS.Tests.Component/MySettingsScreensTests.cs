// SPDX-License-Identifier: Apache-2.0
using AngleSharp.Dom;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Settings;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13890 (boards SettingsProfile, SettingsFieldMissing, NotifSettings*, QuietHours) — the settings as the app draws them.
public sealed class MySettingsScreensTests : FlowOSTestContext
{
    private const string Kyiv = "Europe/Kyiv";
    private static readonly QuietHoursDto Night = new(true, new TimeOnly(22, 0), new TimeOnly(8, 0), Kyiv, QuietHoursPassThrough.ClassChange);

    private readonly IMySettingsClient _settings = Substitute.For<IMySettingsClient>();
    private readonly Guid _actor = Guid.NewGuid();

    public MySettingsScreensTests() => Services.AddSingleton(_settings);

    private PlatformActorId Actor => new(_actor);

    private IRenderedComponent<MyProfileFields> DrawProfile(Action? saved = null, Func<Exception, bool>? failure = null, string? photo = null)
    {
        _settings.GetProfileAsync(Actor, Arg.Any<CancellationToken>()).Returns(new MyProfile("Olena", "Kyiv", "O", photo));
        return Render<MyProfileFields>(p => p.Add(x => x.ActorId, _actor).Add(x => x.OnSaved, () => saved?.Invoke()).Add(x => x.OnFailure, failure));
    }

    private IRenderedComponent<MyNotices> DrawNotices(QuietHoursDto? hours = null, DevicePushState push = DevicePushState.Unsupported, Action<string>? chat = null, params NoticeChannel[] channels)
    {
        _settings.GetNoticesAsync(Actor, Kyiv, Arg.Any<CancellationToken>()).Returns(new MyNoticeSettings(channels, hours ?? Night));
        return Render<MyNotices>(p => p.Add(x => x.ActorId, _actor).Add(x => x.TimeZoneId, Kyiv).Add(x => x.Push, push).Add(x => x.OnChat, address => chat?.Invoke(address)));
    }

    [Fact]
    public void ASavedName_IsTold_AndTheHostReadsThePersonAgain()
    {
        var told = 0;
        _settings.SaveNameAsync(Actor, " Olena B ", Arg.Any<CancellationToken>()).Returns(new SettingSaved("Olena B"));
        var cut = DrawProfile(() => told++);

        cut.Find("input[name=DisplayName]").Change(" Olena B ");

        Assert.Equal("Olena B", cut.Find("input[name=DisplayName]").GetAttribute("value"));
        Assert.Equal(1, told);
    }

    [Fact]
    public void ARefusal_StandsUnderItsOwnField_AndKeepsWhatWasTyped()
    {
        var told = 0;
        _settings.SaveNameAsync(Actor, "", Arg.Any<CancellationToken>()).Returns(new SettingSaved("Olena", "Enter a name."));
        var cut = DrawProfile(() => told++);

        cut.Find("input[name=DisplayName]").Change("");

        Assert.Equal("Enter a name.", Assert.Single(cut.FindAll("[role=alert]")).TextContent.Trim());
        Assert.Equal("true", cut.Find("input[name=DisplayName]").GetAttribute("aria-invalid"));
        Assert.Null(cut.Find("input[name=Location]").GetAttribute("aria-invalid"));
        Assert.Equal("", cut.Find("input[name=DisplayName]").GetAttribute("value"));
        Assert.Equal(0, told);
    }

    [Fact]
    public void AFailedSave_IsSaidUnderTheField_UnlessTheHostAnsweredIt()
    {
        _settings.SaveCityAsync(Actor, "Lviv", Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException());

        var cut = DrawProfile();
        cut.Find("input[name=Location]").Change("Lviv");
        Assert.Single(cut.FindAll("[role=alert]"));

        var answered = DrawProfile(failure: _ => true);
        answered.Find("input[name=Location]").Change("Lviv");
        Assert.Empty(answered.FindAll("[role=alert]"));
    }

    // #14123 (boards SettingsAvatar, SettingsAvatarEmpty, UploadCropAvatar) — the photo is changed in the app itself, by the same sheet as on the web.
    [Fact]
    public void TheFramedPhoto_IsSaved_AndStandsInTheSheetAndInTheRow()
    {
        var told = 0;
        byte[]? sent = null;
        _settings.SavePhotoAsync(Actor, "image/jpeg", Arg.Do<byte[]>(b => sent = b), Arg.Any<CancellationToken>()).Returns(new PhotoSaved("https://host/media/new"));
        var cut = DrawProfile(() => told++);

        PickAPhoto(cut);

        cut.WaitForAssertion(() => Assert.Equal("https://host/media/new", cut.Find(".fsh-sheet .pinf-avatar-img").GetAttribute("src")));
        Assert.Equal("https://host/media/new", cut.Find(".mpf-photo img").GetAttribute("src"));
        Assert.Equal("cropped"u8.ToArray(), sent);
        Assert.Equal(1, told);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void ARefusedPhoto_SaysWhyInTheSheet_AndTheOldOneStands()
    {
        var told = 0;
        _settings.SavePhotoAsync(Actor, Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>()).Returns(new PhotoSaved(null, "Too large."));
        var cut = DrawProfile(() => told++);

        PickAPhoto(cut);

        cut.WaitForAssertion(() => Assert.Equal("Too large.", cut.Find(".fsh-sheet [role=alert]").TextContent));
        Assert.Empty(cut.FindAll(".pinf-avatar-img"));
        Assert.Equal(0, told);
    }

    [Fact]
    public void AFailedPhoto_IsSaidInTheSheet_UnlessTheHostAnsweredIt()
    {
        _settings.SavePhotoAsync(Actor, Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException());

        var cut = DrawProfile();
        PickAPhoto(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsh-sheet [role=alert]")));

        var asked = 0;
        var answered = DrawProfile(failure: _ => ++asked > 0);
        PickAPhoto(answered);
        answered.WaitForAssertion(() => Assert.Equal(1, asked));
        Assert.Empty(answered.FindAll("[role=alert]"));
    }

    [Fact]
    public void ThePhoto_IsRemoved_AndTheLetterStandsInItsPlace()
    {
        _settings.RemovePhotoAsync(Actor, Arg.Any<CancellationToken>()).Returns(new PhotoSaved(null));
        var cut = DrawProfile(photo: "https://host/media/old");
        cut.Find("[data-testid=settings-photo]").Click();

        cut.Find(".pinf-avatar-remove").Click();

        Assert.Empty(cut.FindAll(".pinf-avatar-img, .pinf-avatar-remove, .mpf-photo img"));
        Assert.Equal("O", cut.Find(".fsh-sheet .pinf-avatar-initial").TextContent);
    }

    [Fact]
    public void DoneOfTheDock_ClosesTheSheet_AndLeavesTheDockAsItWas()
    {
        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();
        var cut = DrawProfile();
        Assert.Null(dock.Current);
        cut.Find("[data-testid=settings-photo]").Click();

        cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!).OnClick.InvokeAsync());

        Assert.Empty(cut.FindAll(".fsh-sheet"));
        Assert.Null(dock.Current);
    }

    private void PickAPhoto(IRenderedComponent<MyProfileFields> cut)
    {
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult("Y3JvcHBlZA==");
        cut.Find("[data-testid=settings-photo]").Click();
        cut.FindComponent<Microsoft.AspNetCore.Components.Forms.InputFile>().UploadFiles(InputFileContent.CreateFromText("the original picked bytes", "photo.jpg", contentType: "image/jpeg"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fu-crop-acts")));
        cut.Find(".fu-crop-acts .fu-trigger").Click();
    }

    [Theory]
    [InlineData(DevicePushState.Unsupported, null)]
    [InlineData(DevicePushState.CanAsk, "push-device-enable")]
    [InlineData(DevicePushState.Denied, "push-device-how")]
    [InlineData(DevicePushState.On, "")]
    public void ThePushRow_SaysWhatThePhoneAllows(DevicePushState state, string? key)
    {
        var cut = DrawNotices(push: state);

        Assert.Equal(key is null ? 0 : 1, cut.FindAll("[data-testid=push-device-row]").Count);
        Assert.Equal(string.IsNullOrEmpty(key) ? [] : [key], cut.FindAll("[data-testid=push-device-row] button").Select(b => b.GetAttribute("data-testid")));
    }

    [Fact]
    public void AChannel_IsConnectedByItsChat_AndTheLinkIsMadeOnlyOnAPress()
    {
        var space = Guid.NewGuid();
        _settings.ConnectAsync(Actor, NoticeChannelKind.Telegram, space, Arg.Any<CancellationToken>()).Returns(new NoticeChannelLink("https://t.me/bot?start=1"));
        string? opened = null;
        var cut = DrawNotices(chat: address => opened = address, channels: [new(NoticeChannelKind.Telegram, space, "Lotus", false), new(NoticeChannelKind.Facebook, null, null, true)]);

        Assert.Empty(cut.FindAll("[data-channel=Facebook] button"));
        _settings.DidNotReceive().ConnectAsync(Arg.Any<PlatformActorId>(), Arg.Any<NoticeChannelKind>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        cut.Find("[data-channel=Telegram] button").Click();

        Assert.Equal("https://t.me/bot?start=1", opened);
    }

    [Fact]
    public void AChannelWithNoLink_SaysWhy()
    {
        _settings.ConnectAsync(Actor, NoticeChannelKind.Instagram, null, Arg.Any<CancellationToken>()).Returns(new NoticeChannelLink(null, "Not now."));
        var cut = DrawNotices(channels: new NoticeChannel(NoticeChannelKind.Instagram, null, null, false));

        cut.Find("[data-channel=Instagram] button").Click();

        Assert.Equal("Not now.", cut.Find("[role=alert]").TextContent);
    }

    [Fact]
    public void WhatPassesTheQuietHours_IsSavedAsItIsSwitched_AndTheRowFollows()
    {
        var both = Night with { PassThrough = QuietHoursPassThrough.ClassChange | QuietHoursPassThrough.Message };
        _settings.SavePassThroughAsync(Actor, both.PassThrough, Kyiv, Arg.Any<CancellationToken>()).Returns(new QuietHoursSaved(both));
        var cut = DrawNotices();
        IElement Row() => cut.Find("[data-testid=quiet-hours]");
        Assert.Contains("22:00 – 08:00", Row().TextContent, StringComparison.Ordinal);

        Row().Click();
        cut.Find("[data-pass=Message]").Click();

        Assert.Contains("a message", Row().TextContent, StringComparison.Ordinal);
        Assert.Equal("true", cut.Find("[data-pass=Message]").GetAttribute("aria-checked"));
    }

    [Fact]
    public void TheHost_IsToldOfASheetThatOpensAndCloses()
    {
        List<bool> told = [];
        var cut = DrawNotices();
        cut.Render(p => p.Add(x => x.OnSheet, open => told.Add(open)));

        cut.Find("[data-testid=quiet-hours]").Click();
        Assert.Equal([true], told);

        cut.InvokeAsync(() => cut.FindComponent<QuietHoursSheet>().Instance.OnClose.InvokeAsync());
        Assert.Equal([true, false], told);
        Assert.Empty(cut.FindComponents<QuietHoursSheet>());
    }

    [Fact]
    public void QuietHoursThatAreOff_OfferOnlyTheirSwitch()
    {
        var off = Night with { IsEnabled = false };
        _settings.SaveQuietHoursAsync(Actor, true, off.Start, off.End, Kyiv, Arg.Any<CancellationToken>()).Returns(new QuietHoursSaved(off, "Not now."));
        var cut = DrawNotices(off);

        cut.Find("[data-testid=quiet-hours]").Click();
        Assert.Empty(cut.FindAll("[data-pass]"));
        cut.Find("[data-testid=quiet-hours-on]").Click();

        Assert.Equal("Not now.", cut.Find("[role=alert]").TextContent);
        Assert.Empty(cut.FindAll("[data-pass]"));
    }
}
