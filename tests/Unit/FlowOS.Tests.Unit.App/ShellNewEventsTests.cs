// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.App.Auth;
using FlowOS.App.PlatformServices;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.Notifications;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// #13850 — the number on the bell.
public sealed class ShellNewEventsTests
{
    private sealed class Events : IMyEventsClient
    {
        public Func<Task<int>> Answer { get; set; } = () => Task.FromResult(3);

        public Task<int> CountNewAsync(PlatformActorId actor, CancellationToken cancellationToken) => Answer();

        public Task<IReadOnlyList<MyEvent>> GetAsync(PlatformActorId actor, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ReadAllAsync(PlatformActorId actor, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ReadAsync(PlatformActorId actor, Guid eventId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task HideAsync(PlatformActorId actor, Guid eventId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Identity : IShellIdentity
    {
        public int SignOuts { get; private set; }

        public void SignIn(ClaimsPrincipal user)
        {
        }

        public void SignOut() => SignOuts++;
    }

    private static readonly Guid Maria = Guid.NewGuid();
    private readonly Events _events = new();
    private readonly Identity _identity = new();

    private ShellNewEvents Build() => new(_events, _identity);

    [Fact]
    public async Task TheCount_IsKnown_AndTheHeadIsToldOnlyWhenItChanges()
    {
        var bell = Build();
        var told = 0;
        bell.Changed += () => told++;

        await bell.ReadAsync(Maria, CancellationToken.None);
        await bell.ReadAsync(Maria, CancellationToken.None);

        Assert.Equal((3, 1), (bell.Count, told));
    }

    [Fact]
    public async Task AFailedRead_KeepsTheNumber()
    {
        var bell = Build();
        await bell.ReadAsync(Maria, CancellationToken.None);
        _events.Answer = () => throw new HttpRequestException("offline");

        await bell.ReadAsync(Maria, CancellationToken.None);

        Assert.Equal(3, bell.Count);
        Assert.Equal(0, _identity.SignOuts);
    }

    [Fact]
    public async Task AnAnswerThatComesAfterTheSignOut_IsDropped()
    {
        var late = new TaskCompletionSource<int>();
        _events.Answer = () => late.Task;
        var bell = Build();
        var reading = bell.ReadAsync(Maria, CancellationToken.None);

        bell.Forget();
        late.SetResult(3);
        await reading;

        Assert.Equal(0, bell.Count);
    }

    [Fact]
    public async Task ASessionEndedElsewhere_SignsThePersonOut()
    {
        _events.Answer = () => throw new FirstPartySignedOutException();

        await Build().ReadAsync(Maria, CancellationToken.None);

        Assert.Equal(1, _identity.SignOuts);
    }
}
