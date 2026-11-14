// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-406 (#10259) — the decisions of the worker that fulfils a wish for a Google Meet link, up to the point where it touches Google and Scheduling.
// The paths that need Google and the class (the patch, SetSlotMeetingLinkCommand) are NOT covered here — their collaborators are concrete classes —
// and are what the staging walk proves with a real account.
public sealed class MeetLinkJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly List<MeetLinkRequest> _items = [];
    private readonly IMeetLinkRequestRepository _requests = Substitute.For<IMeetLinkRequestRepository>();
    private readonly IMeetLinkPreparer _prepare = Substitute.For<IMeetLinkPreparer>();

    public MeetLinkJobTests()
    {
        _requests.GetPendingAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<MeetLinkRequest>>(_items.Where(r => r.State == MeetLinkRequestState.Pending).ToList()));
        _requests.FindBySessionAsync(Arg.Any<TenantId?>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(_items.FirstOrDefault(r => r.TenantId == call.ArgAt<TenantId?>(0) && r.SessionId == call.ArgAt<Guid>(1))));
    }

    private MeetLinkJob BuildJob(bool flagOn)
    {
        var gate = flagOn
            ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.IntegrationsGoogleMeetLink)
            : new OnlyReleaseFlagGate();

        // The adapter, the Google call wrapper and the Scheduling command are only reached after a prepared request — see the class remarks.
        return new MeetLinkJob(
            gate, _requests, _prepare, new RecordMeetLinkAttemptHandler(_requests, new FixedTime(Now)),
            adapter: null!, calls: null!, setLink: null!, slots: null!, completeSync: null!, calendar: null!, new FixedTime(Now), NullLogger<MeetLinkJob>.Instance);
    }

    private MeetLinkRequest Pending()
    {
        var request = MeetLinkRequest.Create(null, Guid.NewGuid(), new PlatformActorId(Guid.NewGuid()), Now);
        _items.Add(request);
        return request;
    }

    [Fact]
    public async Task WithTheFlagOff_DoesNothingAtAll_NotEvenReadingTheQueue()
    {
        Pending();

        var settled = await BuildJob(flagOn: false).RunAsync(CancellationToken.None);

        Assert.Equal(0, settled);
        await _requests.DidNotReceiveWithAnyArgs().GetPendingAsync(default, default);
    }

    [Fact]
    public async Task AnInstructorWithNoGoogleConnection_FailsTheWishAtOnce_WithTheReasonKept()
    {
        var request = Pending();
        _prepare.HandleAsync(request, Arg.Any<CancellationToken>()).Returns(new MeetLinkPreparation(MeetLinkPreparationOutcome.NotConnected));

        var settled = await BuildJob(flagOn: true).RunAsync(CancellationToken.None);

        Assert.Equal(1, settled);
        Assert.Equal(MeetLinkRequestState.Failed, request.State);
        Assert.Equal("not_connected", request.LastError);
    }

    [Fact]
    public async Task ACredentialThatCannotBeUsedYet_WaitsAndCountsTheTry()
    {
        var request = Pending();
        _prepare.HandleAsync(request, Arg.Any<CancellationToken>()).Returns(new MeetLinkPreparation(MeetLinkPreparationOutcome.NoToken));

        var settled = await BuildJob(flagOn: true).RunAsync(CancellationToken.None);

        Assert.Equal(0, settled);
        Assert.Equal(MeetLinkRequestState.Pending, request.State);
        Assert.Equal(1, request.AttemptCount);
        Assert.Equal("no_token", request.LastError);
    }

    [Fact]
    public async Task AWishThatKeepsWaiting_FailsAfterTheLastAllowedTry()
    {
        var request = Pending();
        _prepare.HandleAsync(request, Arg.Any<CancellationToken>()).Returns(new MeetLinkPreparation(MeetLinkPreparationOutcome.NoToken));
        var job = BuildJob(flagOn: true);

        for (var i = 0; i < MeetLinkRequest.MaxAttempts; i++)
            await job.RunAsync(CancellationToken.None);

        Assert.Equal(MeetLinkRequestState.Failed, request.State);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
