// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

public sealed class CountdownPreferenceHandlerTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.From(Guid.NewGuid());
    private readonly ICountdownPreferenceRepository _repository = Substitute.For<ICountdownPreferenceRepository>();

    [Fact]
    public async Task Get_WithoutARow_ReturnsTheDefault()
    {
        var threshold = await new GetCountdownPreferenceHandler(_repository)
            .HandleAsync(new GetCountdownPreferenceQuery(Actor), TestContext.Current.CancellationToken);

        Assert.Equal(CountdownThresholdDefault.Value, threshold);
    }

    [Fact]
    public async Task Get_WithoutARow_ReturnsTheAnswerTheCallerNamed()
    {
        var threshold = await new GetCountdownPreferenceHandler(_repository)
            .HandleAsync(new GetCountdownPreferenceQuery(Actor, CountdownThresholdDefault.LeaderPush), TestContext.Current.CancellationToken);

        Assert.Equal(CountdownThreshold.Minutes15, threshold);
    }

    [Fact]
    public async Task Get_WithARow_ReturnsThePick()
    {
        _repository.FindAsync(Actor, Arg.Any<CancellationToken>())
            .Returns(PlatformCountdownPreference.Create(Actor, CountdownThreshold.Off));

        var threshold = await new GetCountdownPreferenceHandler(_repository)
            .HandleAsync(new GetCountdownPreferenceQuery(Actor), TestContext.Current.CancellationToken);

        Assert.Equal(CountdownThreshold.Off, threshold);
    }

    [Fact]
    public async Task Set_WithoutARow_AddsOne()
    {
        await new SetCountdownPreferenceHandler(_repository)
            .HandleAsync(new SetCountdownPreferenceCommand(Actor, CountdownThreshold.Minutes30), TestContext.Current.CancellationToken);

        await _repository.Received(1).AddAsync(
            Arg.Is<PlatformCountdownPreference>(p => p.ActorId == Actor && p.Threshold == CountdownThreshold.Minutes30), Arg.Any<CancellationToken>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Set_WithARow_ChangesItAndAddsNothing()
    {
        var existing = PlatformCountdownPreference.Create(Actor, CountdownThreshold.Minutes30);
        _repository.FindAsync(Actor, Arg.Any<CancellationToken>()).Returns(existing);

        await new SetCountdownPreferenceHandler(_repository)
            .HandleAsync(new SetCountdownPreferenceCommand(Actor, CountdownThreshold.Minutes15), TestContext.Current.CancellationToken);

        Assert.Equal(CountdownThreshold.Minutes15, existing.Threshold);
        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }
}
