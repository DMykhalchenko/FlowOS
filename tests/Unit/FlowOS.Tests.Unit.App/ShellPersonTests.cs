// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.App.Auth;
using FlowOS.App.PlatformServices;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.Shell;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// #13842 — who the head and the card say is signed in.
public sealed class ShellPersonTests
{
    private sealed class People : IPersonFactsReader
    {
        public Func<Guid, Task<PersonFacts>> Answer { get; set; } = _ => Task.FromResult(new PersonFacts("Марія", "М"));

        public Task<PersonFacts> ReadAsync(PlatformActorId actor, CancellationToken cancellationToken) => Answer(actor.Value);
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
    private readonly People _people = new();
    private readonly Identity _identity = new();

    private ShellPerson Build() => new(_people, _identity);

    [Fact]
    public async Task APersonRead_IsKnown_AndTheScreensAreTold()
    {
        var person = Build();
        var told = 0;
        person.Changed += () => told++;

        await person.ReadAsync(Maria, CancellationToken.None);

        Assert.Equal("Марія", person.Current?.Name);
        Assert.True(told > 0);
    }

    [Fact]
    public async Task AFailedRead_KeepsWhatWasKnown()
    {
        var person = Build();
        await person.ReadAsync(Maria, CancellationToken.None);
        _people.Answer = _ => throw new HttpRequestException("offline");

        await person.ReadAsync(Maria, CancellationToken.None);

        Assert.Equal("Марія", person.Current?.Name);
        Assert.Equal(0, _identity.SignOuts);
    }

    [Fact]
    public async Task AnotherPerson_NeverSeesTheOneBefore_EvenWhenTheirOwnReadFails()
    {
        var person = Build();
        await person.ReadAsync(Maria, CancellationToken.None);
        _people.Answer = _ => throw new HttpRequestException("offline");

        await person.ReadAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Null(person.Current);
    }

    [Fact]
    public async Task AnAnswerThatComesAfterTheSignOut_IsDropped()
    {
        var late = new TaskCompletionSource<PersonFacts>();
        _people.Answer = _ => late.Task;
        var person = Build();
        var reading = person.ReadAsync(Maria, CancellationToken.None);

        person.Forget();
        late.SetResult(new PersonFacts("Марія", "М"));
        await reading;

        Assert.Null(person.Current);
    }

    [Fact]
    public async Task ASessionEndedElsewhere_SignsThePersonOut()
    {
        _people.Answer = _ => throw new FirstPartySignedOutException();

        await Build().ReadAsync(Maria, CancellationToken.None);

        Assert.Equal(1, _identity.SignOuts);
    }
}
