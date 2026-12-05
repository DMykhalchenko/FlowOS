// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X29 / D52-X29b (#11658) — «Меню → Навчання → Запропонувати»: the pick (search, «Мої викладачі», «Через простір») and the request
// (Кому · Що · Коли зручно · Де · Формат, «Надіслати запит»), sent as the same RequestSessionInterestCommand as the practitioner card's.
public sealed class ProposeSessionSheetTests : FlowOSTestContext
{
    // 12:00Z on Tuesday 15 Sep 2026 is 15:00 on the studio clock (Kyiv +3). The request opens on tomorrow's weekday (Wednesday) at 18:00.
    private static readonly DateTimeOffset Now = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly IProposeSessionClient _choices = Substitute.For<IProposeSessionClient>();
    private readonly ISessionInterestClient _interest = Substitute.For<ISessionInterestClient>();
    private readonly ProposeSessionState _state = new();

    private static readonly Guid Breath = Guid.NewGuid();
    private static readonly ProposeTeacher Maria = new(PlatformActorId.New(), "Марія Коваль", ["Hatha", "MyOwnFlow"], Breath, "Простір Дихання");
    private static readonly ProposeTeacher Oleh = new(PlatformActorId.New(), "Олег Бондар", ["Yin"]);
    private static readonly ProposeSpace BreathSpace = new(Breath, "Простір Дихання", [Maria, Oleh]);

    public ProposeSessionSheetTests()
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        Services.AddSingleton(new StudioTime(new ConfigurationBuilder().Build(), new FixedClock(Now)));
        Services.AddScoped(_ => _choices);
        Services.AddScoped(_ => _interest);
        Services.AddScoped(_ => _state);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderSheet(ProposeChoices choices)
    {
        _choices.GetChoicesAsync(_student, Arg.Any<CancellationToken>()).Returns(choices);
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, _student.Value.ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<ProposeSessionSheet>());
    }

    private async Task<IRenderedComponent<CascadingValue<Task<AuthenticationState>>>> OpenAsync(ProposeChoices choices)
    {
        var cut = RenderSheet(choices);
        await cut.InvokeAsync(_state.Open);
        cut.WaitForState(() => cut.FindAll("[data-testid='propose-search']").Count == 1 && !cut.Markup.Contains("role=\"status\""));
        return cut;
    }

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private async Task PressSendAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        await cut.InvokeAsync(() => Dock.Current!.Keys!.Single().OnClick.InvokeAsync());

    [Fact]
    public void Closed_DrawsNothing()
    {
        var cut = RenderSheet(new ProposeChoices([Maria], [BreathSpace]));

        Assert.Empty(cut.FindAll(".pss-body"));
        _choices.DidNotReceiveWithAnyArgs().GetChoicesAsync(default!, default);
    }

    [Fact]
    public async Task Open_ShowsTheSearch_MyTeachers_AndTheSpacesWithTheirTeacherCount()
    {
        var cut = await OpenAsync(new ProposeChoices([Maria], [BreathSpace]));

        Assert.Equal(2, cut.FindAll(".pss-group").Count);
        var teacher = Assert.Single(cut.FindAll("[data-testid='propose-teacher']"));
        Assert.Contains("Марія Коваль", teacher.TextContent);
        // The catalogue discipline in the reader's words, lowercased, then the space; a teacher's own discipline is shown by its own name.
        Assert.Contains("hatha, myownflow · Простір Дихання", teacher.QuerySelector(".pss-row-meta")!.TextContent);
        var space = Assert.Single(cut.FindAll("[data-testid='propose-space']"));
        Assert.Contains("Простір Дихання", space.TextContent);
        Assert.Contains("2", space.QuerySelector(".pss-row-meta")!.TextContent);
    }

    [Fact]
    public async Task WithNoTeachersOfOnesOwn_TheSheetOpensOnTheSearch_WithNoGroupHeads()
    {
        var cut = await OpenAsync(ProposeChoices.None);

        Assert.Single(cut.FindAll("[data-testid='propose-search']"));
        Assert.Empty(cut.FindAll(".pss-group"));
        Assert.Empty(cut.FindAll(".pss-row"));
    }

    [Fact]
    public async Task TypingAName_ShowsTheCatalogueMatches_InPlaceOfTheGroups()
    {
        _choices.SearchAsync(_student, "Олег", Arg.Any<CancellationToken>()).Returns([Oleh]);
        var cut = await OpenAsync(new ProposeChoices([Maria], [BreathSpace]));

        await cut.Find("[data-testid='propose-search']").InputAsync(new ChangeEventArgs { Value = "Олег" });

        cut.WaitForAssertion(() => Assert.Contains("Олег Бондар", Assert.Single(cut.FindAll("[data-testid='propose-teacher']")).TextContent));
        Assert.Empty(cut.FindAll(".pss-group"));
    }

    [Fact]
    public async Task ASearchStillInFlight_IsCancelledWhenTheSheetIsReopened()
    {
        var slow = new TaskCompletionSource<IReadOnlyList<ProposeTeacher>>();
        var token = CancellationToken.None;
        _choices.SearchAsync(_student, "Олег", Arg.Do<CancellationToken>(t => token = t)).Returns(slow.Task);
        var cut = await OpenAsync(new ProposeChoices([Maria], [BreathSpace]));
        // Not awaited: the handler waits on the search held open above.
        var typing = cut.Find("[data-testid='propose-search']").InputAsync(new ChangeEventArgs { Value = "Олег" });
        await _choices.Received(1).SearchAsync(_student, "Олег", Arg.Any<CancellationToken>());
        Assert.False(token.IsCancellationRequested);

        await cut.InvokeAsync(_state.Close);
        await cut.InvokeAsync(_state.Open);
        cut.WaitForState(() => cut.FindAll(".pss-group").Count > 0);

        Assert.True(token.IsCancellationRequested);
        await cut.InvokeAsync(() => slow.SetResult([Oleh]));
        await typing;
        Assert.DoesNotContain("Олег Бондар", cut.Markup);
    }

    [Fact]
    public async Task ASearchWithNoMatch_SaysSo()
    {
        _choices.SearchAsync(_student, "Ніхто", Arg.Any<CancellationToken>()).Returns([]);
        var cut = await OpenAsync(ProposeChoices.None);

        await cut.Find("[data-testid='propose-search']").InputAsync(new ChangeEventArgs { Value = "Ніхто" });

        cut.WaitForAssertion(() => Assert.Contains("No one found", cut.Find(".pss-note").TextContent, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ASpace_OpensItsTeachers_AndBackReturnsToThePick()
    {
        var cut = await OpenAsync(new ProposeChoices([], [BreathSpace]));

        await cut.Find("[data-testid='propose-space']").ClickAsync(new());

        Assert.Equal("Простір Дихання", cut.Find(".pss-title").TextContent);
        Assert.Equal(2, cut.FindAll("[data-testid='propose-teacher']").Count);
        // D52-X64 (ProposePickSpace): the back key names the step it returns to, a line says what the space is for, and the
        // rows sit under «Викладачі · N».
        Assert.Equal("Propose a session", cut.Find("[data-testid='propose-back']").TextContent.Trim());
        Assert.Equal("Teachers of this space. The space will be a hint in your request.", cut.Find(".pss-lede").TextContent);
        Assert.Equal("Teachers · 2", cut.Find("[data-testid='propose-space-teachers']").TextContent);

        await cut.Find("[data-testid='propose-back']").ClickAsync(new());

        Assert.Single(cut.FindAll("[data-testid='propose-space']"));
    }

    [Fact]
    public async Task TheRequest_NamesTheTeacher_OffersOnlyCatalogueDisciplines_AndHintsTheSpaceCameBy()
    {
        var cut = await OpenAsync(new ProposeChoices([], [BreathSpace]));
        await cut.Find("[data-testid='propose-space']").ClickAsync(new());

        await cut.FindAll("[data-testid='propose-teacher']")[0].ClickAsync(new());

        Assert.Equal("Марія Коваль", cut.Find(".pss-fact-value").TextContent);
        var what = cut.FindAll(".op-field").First(f => f.TextContent.Contains("optional", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Hatha", what.TextContent);
        Assert.DoesNotContain("MyOwnFlow", what.TextContent);
        // D52-K20: the send is the sheet's dock key, a primary one, not a button in the body.
        var send = Assert.Single(Dock.Current!.Keys!);
        Assert.Equal("Send the request", send.Label);
        Assert.Equal(FlowOS.Web.Components.DockKeyKind.Primary, send.Kind);
        Assert.True(send.Enabled);
        Assert.Empty(cut.FindAll(".pss-body button[class*='send']"));
    }

    [Fact]
    public async Task Send_RequestsTheNextChosenWeekdayAndTime_WithTheDisciplineTheFormatAndTheSpaceHint()
    {
        var cut = await OpenAsync(new ProposeChoices([], [BreathSpace]));
        await cut.Find("[data-testid='propose-space']").ClickAsync(new());
        await cut.FindAll("[data-testid='propose-teacher']")[0].ClickAsync(new());
        var what = cut.FindAll(".op-field").First(f => f.TextContent.Contains("optional", StringComparison.OrdinalIgnoreCase));
        await what.QuerySelectorAll(".opt-chip").First(c => c.TextContent.Contains("Hatha")).ClickAsync(new());
        await cut.FindAll(".pss-format-opt")[0].ClickAsync(new());

        await PressSendAsync(cut);

        // Wednesday 16 Sep, 18:00 in Kyiv (+3) is 15:00Z.
        await _interest.Received(1).RequestAsync(_student, Maria.ActorId, new DateTimeOffset(2026, 9, 16, 15, 0, 0, TimeSpan.Zero),
            SessionFormat.Group, null, new TenantId(Breath), "Hatha", Arg.Any<CancellationToken>());
        Assert.False(_state.IsOpen);
        Assert.Null(Dock.Current?.Keys);
    }

    [Fact]
    public async Task TheSendKey_IsOnTheDockOnlyWhileTheRequestStepIsUp()
    {
        var cut = await OpenAsync(new ProposeChoices([Oleh], []));
        Assert.Null(Dock.Current?.Keys);

        await cut.Find("[data-testid='propose-teacher']").ClickAsync(new());
        Assert.Single(Dock.Current!.Keys!);

        await cut.InvokeAsync(_state.Close);
        Assert.Null(Dock.Current?.Keys);
    }

    [Fact]
    public async Task ARefusedRequest_StaysOpen_WithTheReasonInWords()
    {
        _interest.RequestAsync(default!, default!, default, default, default, default, default, default)
            .ThrowsAsyncForAnyArgs(new InvalidOperationException("relationships.interest_discipline_unknown"));
        var cut = await OpenAsync(new ProposeChoices([Oleh], []));
        await cut.Find("[data-testid='propose-teacher']").ClickAsync(new());

        await PressSendAsync(cut);

        Assert.True(_state.IsOpen);
        Assert.NotEmpty(cut.Find("[role='alert']").TextContent.Trim());
        Assert.DoesNotContain("relationships.", cut.Find("[role='alert']").TextContent);
    }

    [Fact]
    public async Task ANonDomainFailure_ShowsTheGenericError_NotTheExceptionText()
    {
        _interest.RequestAsync(default!, default!, default, default, default, default, default, default)
            .ThrowsAsyncForAnyArgs(new InvalidOperationException("A second operation was started on this context instance"));
        var cut = await OpenAsync(new ProposeChoices([Oleh], []));
        await cut.Find("[data-testid='propose-teacher']").ClickAsync(new());

        await PressSendAsync(cut);

        Assert.True(_state.IsOpen);
        Assert.DoesNotContain("second operation", cut.Find("[role='alert']").TextContent);
    }

    private void FlagOn() => Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeek));

    [Fact]
    public async Task WithTheFlagOff_NothingOffersARequestToEveryone()
    {
        var cut = await OpenAsync(new ProposeChoices([Maria], [BreathSpace]));

        Assert.Empty(cut.FindAll("[data-testid='propose-everyone']"));
    }

    [Fact]
    public async Task ARequestToEveryone_NeedsDaysPartsAndPlace_AndIsSentAsAnOpenOne()
    {
        FlagOn();
        _choices.GetPlaces().Returns([new ProposePlace(new SeekPlace("kyiv", "podil"), "Київ · Поділ")]);
        var cut = await OpenAsync(ProposeChoices.None);

        await cut.Find("[data-testid='propose-everyone']").ClickAsync(new());

        Assert.Contains("All teachers", cut.Find("[data-testid='propose-to']").TextContent);
        Assert.False(Assert.Single(Dock.Current!.Keys!).Enabled);

        var days = cut.FindComponent<OptionPicker<SeekDays>>();
        var parts = cut.FindComponent<OptionPicker<PartsOfDay>>();
        var place = cut.FindComponents<OptionPicker<string>>().Single(p => p.Instance.Name == "propose-place");
        await cut.InvokeAsync(() => days.Instance.ValuesChanged.InvokeAsync([SeekDays.Tuesday, SeekDays.Thursday]));
        await cut.InvokeAsync(() => parts.Instance.ValuesChanged.InvokeAsync([PartsOfDay.Evening]));
        Assert.False(Dock.Current!.Keys!.Single().Enabled);
        await cut.InvokeAsync(() => place.Instance.ValueChanged.InvokeAsync("kyiv/podil"));
        Assert.True(Dock.Current!.Keys!.Single().Enabled);

        Assert.Empty(cut.FindAll("textarea[name='propose-note']"));
        await PressSendAsync(cut);

        await _choices.Received(1).SendToEveryoneAsync(_student, new SeekWhen(SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, null),
            SessionFormat.Group, null, new SeekPlace("kyiv", "podil"), Arg.Any<CancellationToken>());
        await _interest.DidNotReceiveWithAnyArgs().RequestAsync(default!, default!, default, default, default, default, default, default);
        Assert.False(_state.IsOpen);
    }

    // D52-X63m: a profile opens the request with its teacher. No date is asked (D52-X63l).
    [Fact]
    public async Task APrefilledTeacher_OpensTheRequest_AndSendsDaysAndParts_WithNoDate()
    {
        FlagOn();
        var cut = RenderSheet(new ProposeChoices([Maria], [BreathSpace]));

        await cut.InvokeAsync(() => _state.Open(new ProposePrefill(Maria.ActorId)));

        cut.WaitForAssertion(() => Assert.Equal("Марія Коваль", cut.Find(".pss-fact-value").TextContent));
        Assert.Empty(cut.FindAll("[name='propose-time']"));
        Assert.False(Dock.Current!.Keys!.Single().Enabled);

        await cut.InvokeAsync(() => cut.FindComponent<OptionPicker<SeekDays>>().Instance.ValuesChanged.InvokeAsync([SeekDays.Wednesday]));
        await cut.InvokeAsync(() => cut.FindComponent<OptionPicker<PartsOfDay>>().Instance.ValuesChanged.InvokeAsync([PartsOfDay.Evening]));
        var note = cut.Find("textarea[name='propose-note']");
        Assert.Equal("200", note.GetAttribute("maxlength"));
        note.Change("болить коліно");
        await PressSendAsync(cut);

        await _choices.Received(1).SendToTeacherAsync(_student, Maria.ActorId, new SeekWhen(SeekDays.Wednesday, PartsOfDay.Evening, null),
            SessionFormat.Individual, null, new TenantId(Breath), "болить коліно", Arg.Any<CancellationToken>());
        await _interest.DidNotReceiveWithAnyArgs().RequestAsync(default!, default!, default, default, default, default, default, default);
    }

    [Fact]
    public async Task APrefilledTeacherWhoIsNotOnesOwn_IsLookedUp()
    {
        FlagOn();
        _choices.FindTeacherAsync(_student, Oleh.ActorId, Arg.Any<CancellationToken>()).Returns(Oleh);
        var cut = RenderSheet(ProposeChoices.None);

        await cut.InvokeAsync(() => _state.Open(new ProposePrefill(Oleh.ActorId)));

        cut.WaitForAssertion(() => Assert.Equal("Олег Бондар", cut.Find(".pss-fact-value").TextContent));
    }

    [Fact]
    public async Task AFailedLoad_OffersARetry_ThatLoadsAgain()
    {
        _choices.GetChoicesAsync(_student, Arg.Any<CancellationToken>()).Returns(
            _ => throw new InvalidOperationException("db down"),
            _ => Task.FromResult(new ProposeChoices([Maria], [])));
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, _student.Value.ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<ProposeSessionSheet>());
        await cut.InvokeAsync(_state.Open);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pss-text-key")));

        await cut.Find(".pss-text-key").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='propose-teacher']")));
    }
}
