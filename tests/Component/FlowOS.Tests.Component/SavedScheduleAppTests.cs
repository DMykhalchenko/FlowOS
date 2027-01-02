// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Offline;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// ADR-0031 in the app (#14130; boards OfflineSnapshot, SecurityFullDevice): the parts the app and the site share, with the device side recorded.
public sealed class SavedScheduleAppTests : FlowOSTestContext
{
    private static readonly Guid Ann = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 9, 0, 0, TimeSpan.Zero);

    private readonly RecordingStore _store = new();

    public SavedScheduleAppTests() => Services.AddScoped<IOfflineSnapshotStore>(_ => _store);

    [Fact]
    public void TheStart_ShowsTheSavedClasses_WithWhenTheyWereSaved_AndNoKeyButItsOwn()
    {
        _store.Saved = new SavedSchedule("Ваш розклад", "Збережено вчора, 21:40", "Розклад збережено на цьому пристрої.",
            [new SavedScheduleDay("Сьогодні", "пн, 12 жовтня", [new SavedScheduleRow("12:00", "Мобільність", "Простір Дихання", "записано")])]);

        var cut = Render<OfflineStart>(p => p.Add(s => s.OnRetry, EventCallback.Empty).Add(s => s.ShowSaved, true));

        cut.WaitForAssertion(() => Assert.Equal("Збережено вчора, 21:40", cut.Find(".svs-when").TextContent));
        Assert.Equal("Сьогодні", cut.Find(".svs-day-name").TextContent);
        Assert.Equal("12:00", cut.Find(".svs-time").TextContent);
        Assert.Equal("Мобільність", cut.Find(".svs-name").TextContent);
        Assert.Equal("записано", cut.Find(".svs-status").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=saved-schedule] a, [data-testid=saved-schedule] button"));
    }

    [Fact]
    public void WithNoCopy_TheStartIsAsItWas()
    {
        var cut = Render<OfflineStart>(p => p.Add(s => s.OnRetry, EventCallback.Empty).Add(s => s.ShowSaved, true));

        cut.WaitForAssertion(() => Assert.Equal(1, _store.Reads));
        Assert.Empty(cut.FindAll("[data-testid=saved-schedule]"));
        Assert.NotEmpty(cut.FindAll(".ofs-retry"));
    }

    [Fact]
    public void OneWhoIsNotKnownToHaveSignedIn_IsNotShownACopy()
    {
        Render<OfflineStart>(p => p.Add(s => s.OnRetry, EventCallback.Empty));

        Assert.Equal(0, _store.Reads);
    }

    [Fact]
    public void TheEndOfASignIn_DeletesTheCopyOnce_AndANewOneDeletesItAgain()
    {
        var cut = Render<OfflineSnapshotEnd>(p => p.Add(e => e.SignedOut, false));
        Assert.Equal(0, _store.Cleared);

        cut.Render(p => p.Add(e => e.SignedOut, true));
        cut.Render(p => p.Add(e => e.SignedOut, true));
        Assert.Equal(1, _store.Cleared);

        cut.Render(p => p.Add(e => e.SignedOut, false));
        cut.Render(p => p.Add(e => e.SignedOut, true));
        Assert.Equal(2, _store.Cleared);
    }

    [Fact]
    public void TheWriter_WritesAgain_WhenTheScreenReadsAgain_AndKeepsTheBoundOfTheSignIn()
    {
        Flag(on: true);
        _store.Enabled = true;
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(Now);
        Services.AddSingleton(clock);
        var cut = Write(reading: 1);
        cut.WaitForAssertion(() => Assert.Single(_store.Written));

        cut.Render(p => p.Add(w => w.Reading, 1));
        Assert.Single(_store.Written);
        cut.Render(p => p.Add(w => w.Reading, 2));
        cut.WaitForAssertion(() => Assert.Equal(2, _store.Written.Count));

        Assert.All(_store.Written, w => Assert.Equal(Ann, w.Actor));
        Assert.Equal(Now.AddHours(3), _store.Written[0].EndsAt);
        Assert.Equal([Ann, Ann], _store.Synced);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void NothingIsWritten_WhileTheSwitchOrTheFeatureIsOff(bool flag, bool enabled)
    {
        Flag(flag);
        _store.Enabled = enabled;

        Write(reading: 1);

        Assert.Empty(_store.Written);
    }

    [Fact]
    public void TheSwitch_IsOffAtFirst_AndTurnsOnAndOff()
    {
        Flag(on: true);
        var person = Substitute.For<AuthenticationStateProvider>();
        person.GetAuthenticationStateAsync().Returns(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, Ann.ToString())], "test"))));
        Services.AddSingleton(person);

        var cut = Render<OfflineSnapshotSetting>();
        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find("[role=switch]").GetAttribute("aria-checked")));

        cut.Find("[role=switch]").Click();
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("[role=switch]").GetAttribute("aria-checked")));
        cut.Find("[role=switch]").Click();
        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find("[role=switch]").GetAttribute("aria-checked")));
        Assert.Equal([(Ann, true), (Ann, false)], _store.Switched);
    }

    private IRenderedComponent<OfflineSnapshotWriter> Write(int reading)
    {
        var bookings = Substitute.For<IStudentBookingClient>();
        bookings.GetUpcomingBookingsAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<EnrichedBookingDto>>([]));
        Services.AddScoped(_ => bookings);
        return Render<OfflineSnapshotWriter>(p => p.Add(w => w.ActorId, Ann).Add(w => w.SignedInFor, TimeSpan.FromHours(3)).Add(w => w.Reading, reading));
    }

    private void Flag(bool on)
    {
        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.PwaOfflineSnapshot).Returns(on);
        Services.AddSingleton(flags);
    }

    private sealed class RecordingStore : IOfflineSnapshotStore
    {
        public bool Enabled { get; set; }

        public SavedSchedule? Saved { get; set; }

        public int Reads { get; private set; }

        public int Cleared { get; private set; }

        public List<(Guid Actor, bool On)> Switched { get; } = [];

        public List<Guid> Synced { get; } = [];

        public List<(Guid Actor, DateTimeOffset EndsAt)> Written { get; } = [];

        public ValueTask<bool> IsEnabledAsync(Guid actorId) => ValueTask.FromResult(Enabled);

        public ValueTask<bool> OfferShownAsync(Guid actorId) => ValueTask.FromResult(false);

        public ValueTask SetEnabledAsync(Guid actorId, bool on)
        {
            Enabled = on;
            Switched.Add((actorId, on));
            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> WriteAsync(Guid actorId, string scope, IReadOnlyList<OfflineSnapshotEntry> entries, DateTimeOffset sessionEndsAtUtc)
        {
            Written.Add((actorId, sessionEndsAtUtc));
            return ValueTask.FromResult(true);
        }

        public ValueTask SyncAsync(Guid actorId, string scope)
        {
            Synced.Add(actorId);
            return ValueTask.CompletedTask;
        }

        public ValueTask ClearSnapshotAsync()
        {
            Cleared++;
            return ValueTask.CompletedTask;
        }

        public ValueTask<SavedSchedule?> ReadAsync(string language)
        {
            Reads++;
            return ValueTask.FromResult(Saved);
        }

        public ValueTask ClearAllAsync() => ValueTask.CompletedTask;
    }
}
