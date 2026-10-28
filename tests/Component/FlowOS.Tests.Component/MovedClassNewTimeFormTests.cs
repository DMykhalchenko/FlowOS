// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7347 / DEC-385 (boards EditWhenMoved, EditWhenMovedBusy) — the form «Змінити» in its date-and-time mode, opened by «Обрати новий час»: a date filled «a week on» when the hall is free,
// empty with the hall's refusal in words when it is not; one key «Обрати», disabled until there is a date; it saves through ChooseNewTime and goes back.
public sealed class MovedClassNewTimeFormTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Was = new(2099, 6, 3, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset NewStart = new(2099, 6, 10, 10, 0, 0, TimeSpan.Zero);

    private sealed class FakeMovedClassClient(bool free, Exception? refuse = null, Exception? notWaiting = null) : IMovedClassClient
    {
        public List<(DateTimeOffset Start, DateTimeOffset End)> Chosen { get; } = [];

        public Task<NewTimeSuggestionDto> SuggestNewTimeAsync(TenantId? tenantId, Guid slotId, PlatformActorId? actorId, CancellationToken cancellationToken)
            => notWaiting is null
                ? Task.FromResult(new NewTimeSuggestionDto(NewStart, NewStart.AddHours(1), free, "Вечірня віньяса", Was))
                : Task.FromException<NewTimeSuggestionDto>(notWaiting);

        public Task<ScheduleSlotDto> ChooseNewTimeAsync(TenantId? tenantId, Guid slotId, DateTimeOffset startUtc, DateTimeOffset endUtc, PlatformActorId? actorId, CancellationToken cancellationToken)
        {
            if (refuse is not null)
                return Task.FromException<ScheduleSlotDto>(refuse);

            Chosen.Add((startUtc, endUtc));
            return Task.FromResult(new ScheduleSlotDto(slotId, "Вечірня віньяса", startUtc, endUtc, 10, "BookingOpen"));
        }
    }

    private (IRenderedComponent<MovedClassNewTimeForm> Cut, FakeMovedClassClient Client, Func<bool> Done) RenderForm(FakeMovedClassClient client)
    {
        Services.AddScoped<IMovedClassClient>(_ => client);
        var done = false;
        var cut = Render<MovedClassNewTimeForm>(ps => ps
            .Add(p => p.TenantId, TenantId.New())
            .Add(p => p.SlotId, Guid.NewGuid())
            .Add(p => p.OnDone, EventCallback.Factory.Create(this, () => { done = true; })));
        return (cut, client, () => done);
    }

    private DockKey ChooseKey() => Services.GetRequiredService<ShellDockState>().AllKeys().Single(k => k.Label == "Choose");

    [Fact]
    public void AFreeHall_OpensWithTheDateFilled_TheHint_AndAnEnabledKey_AndTheHeadingNamesTheOldTime()
    {
        var (cut, _, _) = RenderForm(new FakeMovedClassClient(free: true));

        cut.WaitForAssertion(() => Assert.Contains("A week on, the same time: the hall is free.", cut.Markup));
        Assert.Contains("New time · Вечірня віньяса", cut.Markup);
        Assert.Contains("was ", cut.Find(".mcn-was").TextContent);
        Assert.True(ChooseKey().Enabled);
        Assert.Empty(cut.FindAll(".mcn-reason"));
    }

    [Fact]
    public void ALengthAndARepeat_AreNotOffered_TheRangeIsARowOnly()
    {
        var (cut, _, _) = RenderForm(new FakeMovedClassClient(free: true));

        cut.WaitForAssertion(() => Assert.Contains("wzw-range", cut.Markup));
        Assert.Empty(cut.FindAll("[aria-label='Repeat']"));
        Assert.DoesNotContain("45 min", cut.Markup);
    }

    [Fact]
    public void ABusyHall_OpensWithNoDate_TheRefusalInWords_ADisabledKey_AndItsReasonAboveTheDock()
    {
        var (cut, _, _) = RenderForm(new FakeMovedClassClient(free: false));

        cut.WaitForAssertion(() => Assert.Contains("The hall is taken a week on. Choose another date.", cut.Markup));
        Assert.Empty(cut.FindAll(".wzw-day--on"));
        Assert.False(ChooseKey().Enabled);
        Assert.Contains("Choose a date", cut.Find(".mcn-reason").TextContent);
    }

    [Fact]
    public void PickingADate_InABusyForm_EnablesTheKey()
    {
        var (cut, _, _) = RenderForm(new FakeMovedClassClient(free: false));
        cut.WaitForAssertion(() => Assert.False(ChooseKey().Enabled));

        cut.FindAll("button.wzw-day:not(.wzw-day--other)").Last().Click();

        cut.WaitForAssertion(() => Assert.True(ChooseKey().Enabled));
        Assert.Empty(cut.FindAll(".mcn-reason"));
    }

    [Fact]
    public async Task Choosing_SavesTheSuggestedTime_AtTheSameLength_AndGoesBack()
    {
        var (cut, client, done) = RenderForm(new FakeMovedClassClient(free: true));
        cut.WaitForAssertion(() => Assert.True(ChooseKey().Enabled));

        await cut.InvokeAsync(() => ChooseKey().OnClick.InvokeAsync());

        var chosen = Assert.Single(client.Chosen);
        Assert.Equal(NewStart, chosen.Start);
        Assert.Equal(NewStart.AddHours(1), chosen.End);
        Assert.True(done());
    }

    [Fact]
    public async Task ARefusal_IsShownInWords_AndNothingIsSavedOrLeft()
    {
        var (cut, client, done) = RenderForm(new FakeMovedClassClient(free: true, refuse: new InvalidOperationException("schedule.hall_unavailable")));
        cut.WaitForAssertion(() => Assert.True(ChooseKey().Enabled));

        await cut.InvokeAsync(() => ChooseKey().OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mcn-notice")));
        Assert.Empty(client.Chosen);
        Assert.False(done());
    }

    [Fact]
    public void AClassThatIsNotWaitingForATime_ShowsThatAndNothingToChoose()
    {
        var (cut, _, _) = RenderForm(new FakeMovedClassClient(free: true, notWaiting: new InvalidOperationException("schedule.slot_not_moved_pending")));

        cut.WaitForAssertion(() => Assert.Contains("This class is not waiting for a new time.", cut.Markup));
        Assert.Empty(cut.FindAll(".wzw"));
    }
}
