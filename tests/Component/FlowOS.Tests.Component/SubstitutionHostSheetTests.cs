// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-255 D21-S1/S2 (#7432, boards Subst, DeskSubst): the host's sheet «Заміна викладача» — the class under the title, the leaders with their state, a teacher asked and an instructor
// assigned. (The test context runs the default resource, so the words assert the English values.)
public sealed class SubstitutionHostSheetTests : FlowOSTestContext
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly Guid Studio = Guid.NewGuid();
    private static readonly Guid SlotId = Guid.NewGuid();
    private static readonly StudioInstructorId Teacher = StudioInstructorId.New();
    private static readonly StudioInstructorId Instructor = StudioInstructorId.New();
    private static readonly StudioInstructorId Busy = StudioInstructorId.New();
    private static readonly DateTimeOffset Start = new(2026, 10, 14, 16, 0, 0, TimeSpan.Zero);

    private readonly ISubstitutionClient _client;
    private int _closed;
    private int _resolved;

    public SubstitutionHostSheetTests()
    {
        _client = Services.GetRequiredService<ISubstitutionClient>();
    }

    private static SubstitutionSheetView View(bool inSeries = false, SubstitutionRequestId? pending = null, params SubstitutionCandidate[] candidates) =>
        new(new SubstitutionOptionsDto(new ScheduleSlotId(SlotId), "Вечірня віньяса", Start, Start.AddMinutes(75), 14, inSeries, StudioInstructorId.New(), pending,
            candidates.Length > 0
                ? candidates
                : [new SubstitutionCandidate(Teacher, "Олена Коваль", true, null), new SubstitutionCandidate(Instructor, "Остап Гнатюк", false, null), new SubstitutionCandidate(Busy, "Ірина Сидоренко", true, Start)]),
            9);

    private IRenderedComponent<SubstitutionHostSheet> RenderSheet(SubstitutionSheetView? view)
    {
        _client.GetForHostAsync(Actor, Studio, SlotId, Arg.Any<CancellationToken>()).Returns(Task.FromResult(view));
        return Render<SubstitutionHostSheet>(p => p
            .Add(x => x.Actor, Actor)
            .Add(x => x.StudioTenantId, Studio)
            .Add(x => x.SlotId, SlotId)
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => _closed++))
            .Add(x => x.OnResolved, EventCallback.Factory.Create(this, () => _resolved++)));
    }

    private string[] DockLabels() => [.. Services.GetRequiredService<ShellDockState>().Current!.Keys!.Select(k => k.Label)];

    private DockKey DockKeyOf(string label) => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Label == label);

    // D52-D1 (#10828): opened from a class sheet it is a STEP of that panel — no sheet of its own, and «Назад» stays in the panel's foot, so it is a plain key (a foot drops the Exit role).
    [Fact]
    public void Inline_IsAStepOfThePanel_NoSheetOfItsOwn_AndBackIsAPlainKey()
    {
        _client.GetForHostAsync(Actor, Studio, SlotId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<SubstitutionSheetView?>(View()));
        var cut = Render<SubstitutionHostSheet>(p => p
            .Add(x => x.Actor, Actor)
            .Add(x => x.StudioTenantId, Studio)
            .Add(x => x.SlotId, SlotId)
            .Add(x => x.Inline, true)
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => _closed++)));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".shs-leader").Count));
        Assert.Empty(cut.FindAll(".fsh-sheet"));

        var back = Services.GetRequiredService<ShellDockState>().Current!.Keys!.First();
        Assert.Equal("Back", back.Label);
        Assert.NotEqual(DockRoles.Exit, back.Role);

        // The panel's foot draws these very keys as round keys (D52-D1: «Назад · Запросити»): each is an ar-key with its ar-circle.
        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;
        Assert.Equal(["Back", "Ask"], keys.Select(k => k.Label));
        var foot = Render<ActionRow>(p => p.Add(r => r.Keys, keys).Add(r => r.Variant, "foot"));
        var round = foot.FindAll("button.ar-key");
        Assert.Equal(keys.Select(k => k.Label), round.Select(k => k.GetAttribute("aria-label")));
        Assert.All(round, k => Assert.NotNull(k.QuerySelector(".ar-circle")));

        // The negative control: the sheet form keeps the Exit key, as before.
        var sheet = RenderSheet(View());
        sheet.WaitForAssertion(() => Assert.Equal(3, sheet.FindAll(".shs-leader").Count));
        Assert.Equal(DockRoles.Exit, Services.GetRequiredService<ShellDockState>().Current!.Keys!.First().Role);
    }

    [Fact]
    public void TheLeaders_AreListedWithTheirState_AndABusyOneIsInactive()
    {
        var cut = RenderSheet(View());

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".shs-leader").Count));
        var rows = cut.FindAll(".shs-leader");
        Assert.Contains("free", rows[0].TextContent);
        Assert.Contains("instructor", rows[1].TextContent);
        Assert.Contains("busy at", rows[2].TextContent);
        Assert.True(rows[2].HasAttribute("disabled"));
        Assert.Contains("9 people", cut.Find(".shs-told").TextContent);
        Assert.Contains("Вечірня віньяса", cut.Find(".shs-class").TextContent);
    }

    [Fact]
    public void NoLeaderIsPicked_SoTheKeyWaits()
    {
        var cut = RenderSheet(View());

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".shs-leader").Count));
        Assert.Equal(["Back", "Ask"], DockLabels());
        Assert.False(DockKeyOf("Ask").Enabled);
    }

    [Fact]
    public async Task ATeacher_IsAsked_NotAssigned()
    {
        JSInterop.Setup<string>("flowosPushState").SetResult("default");
        JSInterop.Setup<double?>("flowosPushAskDeclinedAt", _ => true).SetResult(null);
        var cut = RenderSheet(View());
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".shs-leader").Count));
        _client.ReplaceAsync(Actor, Studio, SlotId, Teacher.Value, SubstitutionScope.ThisClass, Arg.Any<CancellationToken>()).Returns(Task.FromResult(SubstitutionOutcome.Asked));

        cut.FindAll(".shs-leader")[0].Click();
        Assert.Equal("Ask", DockLabels()[1]);
        await cut.InvokeAsync(() => DockKeyOf("Ask").OnClick.InvokeAsync());

        await _client.Received(1).ReplaceAsync(Actor, Studio, SlotId, Teacher.Value, SubstitutionScope.ThisClass, Arg.Any<CancellationToken>());
        Assert.Equal(1, _resolved);

        // D24-P1 (#7460): a teacher was asked, so the person now waits for her answer — the push ask is offered, naming her.
        Assert.NotNull(Services.GetRequiredService<FlowOS.Web.Notifications.PushAskPrompt>().Current);
    }

    [Fact]
    public async Task AnInstructor_IsAssigned_AndTheKeySaysSo()
    {
        var cut = RenderSheet(View());
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".shs-leader").Count));
        _client.ReplaceAsync(Actor, Studio, SlotId, Instructor.Value, SubstitutionScope.ThisClass, Arg.Any<CancellationToken>()).Returns(Task.FromResult(SubstitutionOutcome.Assigned));

        cut.FindAll(".shs-leader")[1].Click();
        Assert.Equal("Assign", DockLabels()[1]);
        await cut.InvokeAsync(() => DockKeyOf("Assign").OnClick.InvokeAsync());

        await _client.Received(1).ReplaceAsync(Actor, Studio, SlotId, Instructor.Value, SubstitutionScope.ThisClass, Arg.Any<CancellationToken>());
        Assert.Equal(1, _resolved);
    }

    // #12607 — the host picks their own card: it is a teacher card with an account, yet the key says «Призначити» and nobody waits for an answer (no push ask).
    [Fact]
    public async Task TheHostsOwnCard_IsAssigned_NotAsked()
    {
        var cut = RenderSheet(View(candidates: [new SubstitutionCandidate(Teacher, "Олена Коваль", true, null, IsYou: true), new SubstitutionCandidate(Instructor, "Остап Гнатюк", false, null)]));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".shs-leader").Count));
        _client.ReplaceAsync(Actor, Studio, SlotId, Teacher.Value, SubstitutionScope.ThisClass, Arg.Any<CancellationToken>()).Returns(Task.FromResult(SubstitutionOutcome.Assigned));

        cut.FindAll(".shs-leader")[0].Click();
        Assert.Equal("Assign", DockLabels()[1]);
        await cut.InvokeAsync(() => DockKeyOf("Assign").OnClick.InvokeAsync());

        await _client.Received(1).ReplaceAsync(Actor, Studio, SlotId, Teacher.Value, SubstitutionScope.ThisClass, Arg.Any<CancellationToken>());
        Assert.Equal(1, _resolved);
        Assert.Null(Services.GetRequiredService<FlowOS.Web.Notifications.PushAskPrompt>().Current);
    }

    // #12607 — a refusal reaches the person as a sentence: a known code is translated, an unknown one is the shared «something went wrong», never «Error: <key>».
    [Theory]
    [InlineData("substitution.cannot_ask_yourself", "You don't need to invite yourself")]
    [InlineData("substitution.some_future_code", "An unexpected error occurred")]
    public async Task ARefusal_IsNeverShownAsARawKey(string code, string shown)
    {
        var cut = RenderSheet(View());
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".shs-leader").Count));
        _client.ReplaceAsync(Actor, Studio, SlotId, Instructor.Value, SubstitutionScope.ThisClass, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<SubstitutionOutcome>(new InvalidOperationException(code)));

        cut.FindAll(".shs-leader")[1].Click();
        await cut.InvokeAsync(() => DockKeyOf("Assign").OnClick.InvokeAsync());

        var notice = cut.Find(".shs-notice").TextContent;
        Assert.Contains(shown, notice, StringComparison.Ordinal);
        Assert.DoesNotContain(code, notice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASeries_CanBeReplacedWhole_AndAClassWithoutOneOffersNoChoice()
    {
        var single = RenderSheet(View());
        single.WaitForAssertion(() => Assert.Equal(3, single.FindAll(".shs-leader").Count));
        Assert.Empty(single.FindAll(".shs-scope-tab"));

        var series = RenderSheet(View(inSeries: true));
        series.WaitForAssertion(() => Assert.Equal(2, series.FindAll(".shs-scope-tab").Count));
        _client.ReplaceAsync(Actor, Studio, SlotId, Instructor.Value, SubstitutionScope.WholeSeries, Arg.Any<CancellationToken>()).Returns(Task.FromResult(SubstitutionOutcome.Assigned));

        series.FindAll(".shs-scope-tab")[1].Click();
        series.FindAll(".shs-leader")[1].Click();
        await series.InvokeAsync(() => DockKeyOf("Assign").OnClick.InvokeAsync());

        await _client.Received(1).ReplaceAsync(Actor, Studio, SlotId, Instructor.Value, SubstitutionScope.WholeSeries, Arg.Any<CancellationToken>());
    }

    // The command refuses a leader who is busy somewhere in the series; the refusal is SHOWN and the sheet stays, nothing reported as answered.
    [Fact]
    public async Task ARefusedReplacement_IsShown_AndIsNotReportedAsResolved()
    {
        var cut = RenderSheet(View());
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".shs-leader").Count));
        _client.ReplaceAsync(Actor, Studio, SlotId, Instructor.Value, SubstitutionScope.ThisClass, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<SubstitutionOutcome>(new InvalidOperationException("schedule.instructor_unavailable")));

        cut.FindAll(".shs-leader")[1].Click();
        await cut.InvokeAsync(() => DockKeyOf("Assign").OnClick.InvokeAsync());

        Assert.Equal(0, _resolved);
        Assert.NotEmpty(cut.Find(".shs-notice").TextContent);
    }

    [Fact]
    public async Task WhileARequestIsAwaited_TheKeyAsksAnother_ByWithdrawingIt()
    {
        var pending = SubstitutionRequestId.New();
        var cut = RenderSheet(View(pending: pending));
        cut.WaitForAssertion(() => Assert.Contains("Ask another", DockLabels()));
        Assert.Empty(cut.FindAll(".shs-leader"));

        await cut.InvokeAsync(() => DockKeyOf("Ask another").OnClick.InvokeAsync());

        await _client.Received(1).WithdrawAsync(Actor, Studio, pending.Value, Arg.Any<CancellationToken>());
        Assert.Equal(0, _resolved);
    }

    [Fact]
    public void AClassThatIsGone_SaysSo_AndOffersOnlyBack()
    {
        var cut = RenderSheet(null);

        cut.WaitForAssertion(() => Assert.Contains("gone", cut.Find(".shs-muted").TextContent));
        Assert.Equal(["Back"], DockLabels());
    }
}
