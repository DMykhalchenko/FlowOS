// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Settings;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13952 (boards SecurityFull, SecurityFullShareOff, SecurityTelegramKey) — «Безпека» as the app draws it.
public sealed class MySecurityBodyTests : FlowOSTestContext
{
    private static readonly ContactSharingDto AllShared = new(true, true, true, PhoneWithSpaces: true, EmailWithSpaces: true, SpacesSwitches: true);

    private static readonly MySecurity Full = new("+380 67 ••• 12 45", true, [], MySignInWayState.Linked, MySignInWayState.NotLinked, MySignInWayState.Unavailable,
        "olena@example.com", false, true, null, AllShared);

    private readonly IMySecurityClient _client = Substitute.For<IMySecurityClient>();
    private readonly Guid _actor = Guid.NewGuid();
    private int _sentToTheWeb;

    public MySecurityBodyTests() => Services.AddSingleton(_client);

    private PlatformActorId Actor => new(_actor);

    private IRenderedComponent<MySecurityBody> Draw(MySecurity security, Func<Exception, bool>? failure = null)
    {
        _client.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns(security);
        return Render<MySecurityBody>(p => p.Add(x => x.ActorId, _actor).Add(x => x.OnWeb, () => _sentToTheWeb++).Add(x => x.OnFailure, failure));
    }

    private static string[] Rows(IRenderedComponent<MySecurityBody> cut) =>
        [.. cut.FindAll(".asr").Select(r => string.Join(" | ", new[] { ".asr-title", ".asr-detail", ".ctxbadge", ".msec-act" }.Select(s => r.QuerySelector(s)?.TextContent.Trim()).Where(t => t is not null)))];

    private static AngleSharp.Dom.IElement Switch(IRenderedComponent<MySecurityBody> cut, string channel, string audience) =>
        cut.Find($".sec-share[data-channel={channel}][data-audience={audience}] button[role=switch]");

    [Fact]
    public void EveryWayToSignIn_IsDrawnWithItsState()
    {
        Assert.Equal(
            [
                "Phone | +380 67 ••• 12 45 · key | Change",
                "Passkey | not added | Add",
                "Telegram | connected | Disconnect",
                "Google | not connected | Add",
                "Facebook | unavailable right now",
                "E-mail and password | olena@example.com | not confirmed | Change",
                "Privacy | cookies, a copy of your data, deletion",
            ],
            Rows(Draw(Full)));
    }

    [Fact]
    public void TheWayTheAccountWasCreatedWith_IsMarked_AndHasNoRemoval()
    {
        var cut = Draw(Full with { Primary = SignInWay.Telegram });

        Assert.Contains("Telegram | connected | primary", Rows(cut));
        Assert.DoesNotContain(cut.FindAll(".msec-act"), k => k.TextContent.Contains("Disconnect", StringComparison.Ordinal));
    }

    [Fact]
    public void AnAccountWithNothing_OffersToAdd_AndShowsNoSwitch()
    {
        var cut = Draw(Full with { Phone = null, PhoneConfirmed = false, Email = null, Passkeys = null, Telegram = MySignInWayState.Unavailable });

        Assert.Equal(["Phone | not added | Add", "Google | not connected | Add", "Facebook | unavailable right now", "E-mail and password | not added | Add"], Rows(cut)[..4]);
        Assert.Empty(cut.FindAll(".sec-share"));
    }

    [Fact]
    public void AKeyOfAWay_SendsToTheWeb_AndChangesNothingHere()
    {
        var cut = Draw(Full);
        var keys = cut.FindAll(".msec-act").Count;
        Assert.Equal(5, keys);

        for (var i = 0; i < keys; i++)
            cut.FindAll(".msec-act")[i].Click();

        Assert.Equal(keys, _sentToTheWeb);
        _client.DidNotReceiveWithAnyArgs().ShareAsync(default, default, default, default, default);
    }

    [Fact]
    public void ASwitch_MovesAtOnce_AndThenShowsWhatIsStored()
    {
        var stored = new TaskCompletionSource<ContactSharingDto>();
        _client.ShareAsync(Actor, TeacherContactDisclosureKind.Phone, ContactAudience.Spaces, false, Arg.Any<CancellationToken>()).Returns(stored.Task);
        var cut = Draw(Full);

        Switch(cut, "Phone", "Spaces").Click();

        Assert.Equal("false", Switch(cut, "Phone", "Spaces").GetAttribute("aria-checked"));
        Assert.Equal("true", Switch(cut, "Phone", "Teachers").GetAttribute("aria-checked"));
        Assert.True(Switch(cut, "Email", "Teachers").HasAttribute("disabled"));

        stored.SetResult(AllShared with { PhoneWithSpaces = false });
        cut.WaitForAssertion(() => Assert.False(Switch(cut, "Phone", "Spaces").HasAttribute("disabled")));
        Assert.Equal("false", Switch(cut, "Phone", "Spaces").GetAttribute("aria-checked"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASwitchThatIsNotSaved_GoesBack_AndItsOwnChannelSaysSo(bool refusedByTheDomain)
    {
        _client.ShareAsync(default, default, default, default, default).ReturnsForAnyArgs<ContactSharingDto>(_ =>
            throw (refusedByTheDomain ? new InvalidOperationException("student.profile_not_found") : new HttpRequestException("no answer")));
        var cut = Draw(Full);

        Switch(cut, "Email", "Teachers").Click();

        Assert.Equal("true", Switch(cut, "Email", "Teachers").GetAttribute("aria-checked"));
        Assert.False(string.IsNullOrWhiteSpace(Assert.Single(cut.FindAll("[role=alert]")).TextContent));
        Assert.Equal("Email", cut.Find("[role=alert]").PreviousElementSibling!.GetAttribute("data-channel"));
    }

    [Fact]
    public void ASectionThatIsNotRead_OffersToTryAgain()
    {
        _client.GetAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("no answer"));
        var cut = Render<MySecurityBody>(p => p.Add(x => x.ActorId, _actor));
        Assert.Empty(cut.FindAll(".asr"));

        _client.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns(Full);
        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.Equal(7, cut.FindAll(".asr").Count));
    }

    [Fact]
    public async Task ComingBackFromTheWeb_ReadsTheWaysAgain()
    {
        var cut = Draw(Full);
        _client.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns(Full with { Google = MySignInWayState.Linked });

        await cut.Instance.ReloadAsync();

        Assert.Contains("Google | connected | Remove", Rows(cut));
    }

    [Fact]
    public void AFailureTheHostAnswers_IsNotSaidHere()
    {
        _client.ShareAsync(default, default, default, default, default).ThrowsAsyncForAnyArgs(new HttpRequestException("signed out"));
        var cut = Draw(Full, _ => true);

        Switch(cut, "Phone", "Teachers").Click();

        Assert.Empty(cut.FindAll("[role=alert]"));
        Assert.Equal("true", Switch(cut, "Phone", "Teachers").GetAttribute("aria-checked"));
    }
}
