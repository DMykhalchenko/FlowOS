// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #6311 — the teacher's own cancellation-window row on /practitioner/settings → «Бронювання».
public sealed class BookingSettingsBodyTests : FlowOSTestContext
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(SpyPolicyClient policy)
    {
        Services.AddSingleton<IPractitionerBookingPolicyClient>(policy);
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Actor.Value.ToString())], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<BookingSettingsBody>());
    }

    [Fact]
    public void ShowsTheStoredWindow()
    {
        var cut = RenderBody(new SpyPolicyClient { Hours = 9 });

        cut.WaitForAssertion(() =>
            Assert.Equal("9", cut.Find("input[name='cancellation-window-hours']").GetAttribute("value")));
    }

    [Fact]
    public void ChangingTheWindow_CommitsInline_ForTheSignedInActor()
    {
        var policy = new SpyPolicyClient();
        var cut = RenderBody(policy);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='cancellation-window-hours']")));

        cut.Find("input[name='cancellation-window-hours']").Change("12");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal((Actor, 12), policy.LastSet);
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    [Fact]
    public void NotANumber_ShowsInlineError_NeverCallsTheClient()
    {
        var policy = new SpyPolicyClient();
        var cut = RenderBody(policy);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='cancellation-window-hours']")));

        cut.Find("input[name='cancellation-window-hours']").Change("soon");

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Null(policy.LastSet);
    }

    [Fact]
    public void RefusedNegativeWindow_ShowsTheLocalizedError_AndRevertsTheBox()
    {
        var policy = new SpyPolicyClient { Hours = 6, Reject = true };
        var cut = RenderBody(policy);
        cut.WaitForAssertion(() =>
            Assert.Equal("6", cut.Find("input[name='cancellation-window-hours']").GetAttribute("value")));

        cut.Find("input[name='cancellation-window-hours']").Change("-3");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("flow-inline-message-error", cut.Markup);
            Assert.Equal("6", cut.Find("input[name='cancellation-window-hours']").GetAttribute("value"));
        });
    }

    // #6957 / DEC-165 / #6978 — the format and room link /practitioner/events/new opens with. Pro is asked by the
    // handler at the write, so a refusal must revert the control, say why and offer the way out.
    private const string LinkField = "input[name='default-meeting-link']";
    private const string FormatLabel = "Default class format";

    private readonly IClassDefaultsClient _defaults = Substitute.For<IClassDefaultsClient>();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWithDefaults(ClassDefaults stored)
    {
        _defaults.GetForTeacherAsync(Actor, Arg.Any<CancellationToken>()).Returns(stored);
        Services.AddSingleton(_defaults);
        var cut = RenderBody(new SpyPolicyClient());
        cut.WaitForAssertion(() => Assert.False(cut.Find(LinkField).HasAttribute("disabled")));
        return cut;
    }

    private static AngleSharp.Dom.IElement FormatPicker(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll(".op-label").First(l => l.TextContent.Contains(FormatLabel)).ParentElement!;

    private static bool IsSelected(AngleSharp.Dom.IElement picker, string option) =>
        picker.QuerySelectorAll(".opt-chip").First(c => c.TextContent.Contains(option)).ClassName!.Contains("opt-chip--sel");

    [Fact]
    public void ShowsTheStoredDefaultFormatAndLink()
    {
        var cut = RenderWithDefaults(new ClassDefaults(ClassFormat.Online, "https://meet.example.com/my-room"));

        Assert.Equal("https://meet.example.com/my-room", cut.Find(LinkField).GetAttribute("value"));
        Assert.True(IsSelected(FormatPicker(cut), "Online"));
    }

    [Fact]
    public void NothingStored_ReadsAsInPerson_WithAnEmptyLink()
    {
        var cut = RenderWithDefaults(ClassDefaults.None);

        Assert.Equal(string.Empty, cut.Find(LinkField).GetAttribute("value") ?? string.Empty);
        Assert.True(IsSelected(FormatPicker(cut), "In person"));
    }

    [Fact]
    public void PickingOnline_CommitsTheFormatForTheSignedInActor_KeepingTheStoredLink()
    {
        var cut = RenderWithDefaults(new ClassDefaults(null, "https://meet.example.com/my-room"));

        FormatPicker(cut).QuerySelectorAll(".opt-chip").First(c => c.TextContent.Contains("Online")).Click();

        cut.WaitForAssertion(() => _defaults.Received(1).SetForTeacherAsync(
            Actor, new ClassDefaults(ClassFormat.Online, "https://meet.example.com/my-room"), Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void TypingALink_CommitsItInline()
    {
        var cut = RenderWithDefaults(ClassDefaults.None);

        cut.Find(LinkField).Change("https://meet.example.com/my-room");

        cut.WaitForAssertion(() =>
        {
            _defaults.Received(1).SetForTeacherAsync(
                Actor, new ClassDefaults(null, "https://meet.example.com/my-room"), Arg.Any<CancellationToken>());
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    [Fact]
    public void ABadLink_ShowsTheSlotsOwnRefusal_AndRevertsTheBox()
    {
        _defaults.SetForTeacherAsync(Actor, Arg.Any<ClassDefaults>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException(DomainErrorCodes.Schedule.MeetingLinkInvalid));
        var cut = RenderWithDefaults(new ClassDefaults(null, "https://meet.example.com/my-room"));

        cut.Find(LinkField).Change("http://insecure.example.com/room");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("flow-inline-message-error", cut.Markup);
            Assert.Equal("https://meet.example.com/my-room", cut.Find(LinkField).GetAttribute("value"));
        });
    }

    [Fact]
    public void WithoutPro_TheRefusalCarriesAnUpgradePath_AndTheRowStaysUsable()
    {
        _defaults.SetForTeacherAsync(Actor, Arg.Any<ClassDefaults>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException(DomainErrorCodes.Platform.ProRequired));
        var cut = RenderWithDefaults(ClassDefaults.None);

        FormatPicker(cut).QuerySelectorAll(".opt-chip").First(c => c.TextContent.Contains("Online")).Click();

        cut.WaitForAssertion(() =>
        {
            var message = cut.Find("p.flow-inline-message-error");
            Assert.Contains("Pro", message.TextContent);
            Assert.Equal("/pricing", message.QuerySelector("a")!.GetAttribute("href"));
            Assert.True(IsSelected(FormatPicker(cut), "In person"));
            Assert.False(cut.Find(LinkField).HasAttribute("disabled"));
        });
    }

    private sealed class SpyPolicyClient : IPractitionerBookingPolicyClient
    {
        public int Hours { get; init; } = 4;
        public bool Reject { get; init; }
        public (PlatformActorId Actor, int Hours)? LastSet { get; private set; }

        public Task<int> GetCancellationWindowHoursAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Hours);

        public Task SetCancellationWindowHoursAsync(PlatformActorId actorId, int hours, CancellationToken cancellationToken)
        {
            if (Reject)
                throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Practitioner.InvalidCancellationWindow);
            LastSet = (actorId, hours);
            return Task.CompletedTask;
        }
    }
}
