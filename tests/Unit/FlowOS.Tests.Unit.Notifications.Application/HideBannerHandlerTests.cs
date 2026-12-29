// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// #7477 — the mark is the person's, so it holds on every device and a new alarm episode shows the card again.
public sealed class HideBannerHandlerTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private readonly IHiddenBannerRepository _repository = Substitute.For<IHiddenBannerRepository>();
    private readonly SteppingClock _clock = new(Now);
    private readonly List<PlatformHiddenBanner> _stored = [];

    public HideBannerHandlerTests()
    {
        _repository.GetByActorAsync(Actor, Arg.Any<CancellationToken>()).Returns(_ => (IReadOnlyList<PlatformHiddenBanner>)_stored.ToList());
        _repository.AddAsync(Arg.Do<PlatformHiddenBanner>(b => _stored.Add(b)), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _repository.RemoveRangeAsync(Arg.Do<IReadOnlyCollection<PlatformHiddenBanner>>(r => _stored.RemoveAll(r.Contains)), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
    }

    private HideBannerHandler Hide => new(_repository, _clock);

    private Task<IReadOnlyList<HiddenBannerDto>> ReadAsync() =>
        new GetHiddenBannersHandler(_repository).HandleAsync(new GetHiddenBannersQuery(Actor), CancellationToken.None);

    [Fact]
    public async Task AHiddenCountdownStrip_IsReadBack_ForThatClassOnly()
    {
        var slot = Guid.NewGuid();
        await Hide.HandleAsync(new HideBannerCommand(Actor, HiddenBannerKind.CountdownStrip, slot, null), CancellationToken.None);

        var hidden = Assert.Single(await ReadAsync());
        Assert.Equal(HiddenBannerKind.CountdownStrip, hidden.Kind);
        Assert.Equal(slot, hidden.SlotId);
        Assert.Null(hidden.AlarmSinceUtc);
    }

    [Fact]
    public async Task HidingTheSameEpisodeTwice_IsOneRow()
    {
        var slot = Guid.NewGuid();
        var command = new HideBannerCommand(Actor, HiddenBannerKind.AlarmCard, slot, Now.AddMinutes(-10));

        await Hide.HandleAsync(command, CancellationToken.None);
        await Hide.HandleAsync(command, CancellationToken.None);

        Assert.Single(await ReadAsync());
    }

    [Fact]
    public async Task ANewAlarmEpisodeOfTheSameClass_IsNotHidden()
    {
        var slot = Guid.NewGuid();
        var first = Now.AddMinutes(-40);
        var second = Now.AddMinutes(-5);
        await Hide.HandleAsync(new HideBannerCommand(Actor, HiddenBannerKind.AlarmCard, slot, first), CancellationToken.None);

        var hidden = await ReadAsync();

        Assert.Contains(hidden, h => h.SlotId == slot && h.AlarmSinceUtc == first);
        Assert.DoesNotContain(hidden, h => h.SlotId == slot && h.AlarmSinceUtc == second);
    }

    [Fact]
    public async Task RowsOlderThanTheRetention_AreDroppedOnTheNextHide()
    {
        var oldSlot = Guid.NewGuid();
        await Hide.HandleAsync(new HideBannerCommand(Actor, HiddenBannerKind.CountdownStrip, oldSlot, null), CancellationToken.None);
        _clock.Now += HideBannerHandler.Retention + TimeSpan.FromDays(1);

        var newSlot = Guid.NewGuid();
        await Hide.HandleAsync(new HideBannerCommand(Actor, HiddenBannerKind.CountdownStrip, newSlot, null), CancellationToken.None);

        Assert.Equal([newSlot], (await ReadAsync()).Select(h => h.SlotId));
    }

    // D52-P11 (#10630) — «Більше не нагадувати» is for good: a later hide of a class banner, long past the retention, keeps the profile reminder hidden.
    [Fact]
    public async Task AHiddenProfileReminder_OutlivesTheRetention()
    {
        await Hide.HandleAsync(new HideBannerCommand(Actor, HiddenBannerKind.ProfileReminderStudent, Actor.Value, null), CancellationToken.None);
        _clock.Now += HideBannerHandler.Retention + TimeSpan.FromDays(200);

        var slot = Guid.NewGuid();
        await Hide.HandleAsync(new HideBannerCommand(Actor, HiddenBannerKind.CountdownStrip, slot, null), CancellationToken.None);

        var hidden = await ReadAsync();
        Assert.Contains(hidden, h => h.Kind == HiddenBannerKind.ProfileReminderStudent && h.SlotId == Actor.Value);
        Assert.Contains(hidden, h => h.Kind == HiddenBannerKind.CountdownStrip && h.SlotId == slot);
    }

    // D52-K24 (#13678) — ✕ on the hint after a class is its 30 days of silence: closing another banner meanwhile must not drop that row early.
    [Fact]
    public async Task AClosedHintAfterAClass_IsKeptForThirtyDays_AndCarriesWhenItWasClosed()
    {
        var ended = Guid.NewGuid();
        var closedAt = _clock.Now;
        await Hide.HandleAsync(new HideBannerCommand(Actor, HiddenBannerKind.WaiterHint, ended, null), CancellationToken.None);

        _clock.Now = closedAt.AddDays(29);
        await Hide.HandleAsync(new HideBannerCommand(Actor, HiddenBannerKind.CountdownStrip, Guid.NewGuid(), null), CancellationToken.None);
        Assert.Equal(closedAt, Assert.Single(await ReadAsync(), h => h.Kind == HiddenBannerKind.WaiterHint && h.SlotId == ended).HiddenAtUtc);

        _clock.Now = closedAt.AddDays(31);
        await Hide.HandleAsync(new HideBannerCommand(Actor, HiddenBannerKind.CountdownStrip, Guid.NewGuid(), null), CancellationToken.None);
        Assert.DoesNotContain(await ReadAsync(), h => h.Kind == HiddenBannerKind.WaiterHint);
    }

    private sealed class SteppingClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
