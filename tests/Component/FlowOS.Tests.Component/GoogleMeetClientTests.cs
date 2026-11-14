// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-406 (#10259) — what the wizard and the draft read and do about the Google Meet link of a class.
public sealed class GoogleMeetClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Owner = new(Guid.NewGuid());

    private readonly List<MeetLinkRequest> _items = [];
    private readonly IMeetLinkRequestRepository _requests = Substitute.For<IMeetLinkRequestRepository>();

    public GoogleMeetClientTests()
    {
        _requests.FindBySessionAsync(Arg.Any<TenantId?>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(_items.FirstOrDefault(r => r.TenantId == call.ArgAt<TenantId?>(0) && r.SessionId == call.ArgAt<Guid>(1))));
        _requests.AddAsync(Arg.Any<MeetLinkRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _items.Add(call.Arg<MeetLinkRequest>());
            return Task.CompletedTask;
        });
        _requests.RemoveAsync(Arg.Any<MeetLinkRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _items.Remove(call.Arg<MeetLinkRequest>());
            return Task.CompletedTask;
        });
    }

    private GoogleMeetClient Build(bool flagOn)
    {
        var services = new ServiceCollection();
        services.AddSingleton(_requests);
        services.AddSingleton(Substitute.For<IPractitionerIntegrationRepository>());
        services.AddSingleton<TimeProvider>(new FixedTime(Now));
        services.AddScoped<RequestMeetLinkHandler>();
        services.AddScoped<RetryMeetLinkHandler>();

        IReleaseFlagGate gate = flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.IntegrationsGoogleMeetLink) : new OnlyReleaseFlagGate();
        return new GoogleMeetClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), gate);
    }

    [Fact]
    public async Task WithTheFlagOff_TheChoiceIsHidden_NothingIsRequested_AndNoStateIsShown()
    {
        var client = Build(flagOn: false);
        var slot = Guid.NewGuid();

        Assert.Equal(GoogleMeetChoice.Hidden, await client.GetChoiceAsync(Owner, CancellationToken.None));
        await client.RequestAsync(null, slot, Owner, CancellationToken.None);

        Assert.Empty(_items);
        Assert.Equal(MeetLinkState.None, await client.GetStateAsync(null, slot, CancellationToken.None));
    }

    [Fact]
    public async Task WithAnInstructorWhoseGoogleIsNotConnected_TheChoiceIsUnavailable()
    {
        var client = Build(flagOn: true);

        Assert.Equal(GoogleMeetChoice.Unavailable, await client.GetChoiceAsync(Owner, CancellationToken.None));
    }

    [Fact]
    public async Task ARequestedLinkIsPending_AFailedOneIsFailed_AndRetryStartsItAgain()
    {
        var client = Build(flagOn: true);
        var slot = Guid.NewGuid();

        await client.RequestAsync(null, slot, Owner, CancellationToken.None);
        Assert.Equal(MeetLinkState.Pending, await client.GetStateAsync(null, slot, CancellationToken.None));

        _items.Single().Fail("google_403", Now);
        Assert.Equal(MeetLinkState.Failed, await client.GetStateAsync(null, slot, CancellationToken.None));

        await client.RetryAsync(null, slot, Owner, CancellationToken.None);
        Assert.Equal(MeetLinkState.Pending, await client.GetStateAsync(null, slot, CancellationToken.None));
    }

    [Fact]
    public async Task Retry_ByAnotherPerson_IsTheSameAnswerAsNoSuchWish()
    {
        var client = Build(flagOn: true);
        var slot = Guid.NewGuid();
        await client.RequestAsync(null, slot, Owner, CancellationToken.None);
        _items.Single().Fail("google_403", Now);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.RetryAsync(null, slot, new PlatformActorId(Guid.NewGuid()), CancellationToken.None));

        Assert.Equal("meet_link_request.not_found", ex.Message);
    }

    [Fact]
    public async Task Drop_RemovesOnlyTheOwnersWish_AndAMissingOneIsNotAnError()
    {
        var client = Build(flagOn: true);
        var slot = Guid.NewGuid();
        await client.RequestAsync(null, slot, Owner, CancellationToken.None);

        await client.DropAsync(null, slot, new PlatformActorId(Guid.NewGuid()), CancellationToken.None);
        Assert.Single(_items);

        await client.DropAsync(null, slot, Owner, CancellationToken.None);
        await client.DropAsync(null, Guid.NewGuid(), Owner, CancellationToken.None);
        Assert.Empty(_items);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
