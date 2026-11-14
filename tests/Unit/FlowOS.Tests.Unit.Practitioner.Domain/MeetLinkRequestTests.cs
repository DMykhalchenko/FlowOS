// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

// DEC-406 (#10259) — the wish for a Google Meet link on a class: Pending until the link is on the class, Failed when it cannot be.
public sealed class MeetLinkRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private static MeetLinkRequest NewRequest(TenantId? tenant = null)
        => MeetLinkRequest.Create(tenant, Guid.NewGuid(), new PlatformActorId(Guid.NewGuid()), Now);

    [Fact]
    public void Create_StartsPending_WithNoAttempts()
    {
        var request = NewRequest(TenantId.New());

        Assert.Equal(MeetLinkRequestState.Pending, request.State);
        Assert.Equal(0, request.AttemptCount);
        Assert.Null(request.LastError);
    }

    [Fact]
    public void Create_ForAClassWithNoStudio_HasNoTenant()
        => Assert.Null(NewRequest().TenantId);

    [Fact]
    public void Create_WithoutASession_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => MeetLinkRequest.Create(null, Guid.Empty, new PlatformActorId(Guid.NewGuid()), Now));

        Assert.Equal("meet_link_request.session_required", ex.Message);
    }

    [Fact]
    public void RecordAttempt_CountsAndKeepsTheReason_AndStaysPending_BelowTheLimit()
    {
        var request = NewRequest();

        request.RecordAttempt("no_event_yet", Now.AddSeconds(20));

        Assert.Equal(MeetLinkRequestState.Pending, request.State);
        Assert.Equal(1, request.AttemptCount);
        Assert.Equal("no_event_yet", request.LastError);
    }

    [Fact]
    public void RecordAttempt_AtTheLimit_FailsTheWish()
    {
        var request = NewRequest();

        for (var i = 0; i < MeetLinkRequest.MaxAttempts; i++)
            request.RecordAttempt("google_pending", Now.AddSeconds(i));

        Assert.Equal(MeetLinkRequestState.Failed, request.State);
    }

    [Fact]
    public void Fail_IsImmediate_AndKeepsTheReason()
    {
        var request = NewRequest();

        request.Fail("not_connected", Now);

        Assert.Equal(MeetLinkRequestState.Failed, request.State);
        Assert.Equal("not_connected", request.LastError);
    }

    [Fact]
    public void MarkReady_ClearsTheError_AndIsTerminal()
    {
        var request = NewRequest();
        request.RecordAttempt("google_pending", Now);

        request.MarkReady(Now.AddSeconds(30));

        Assert.Equal(MeetLinkRequestState.Ready, request.State);
        Assert.Null(request.LastError);
        Assert.Throws<InvalidOperationException>(() => request.RecordAttempt("late", Now));
        Assert.Throws<InvalidOperationException>(() => request.Fail("late", Now));
    }

    [Fact]
    public void Retry_RestartsOnlyAFailedWish_FromZero()
    {
        var request = NewRequest();
        request.Fail("google_403", Now);

        request.Retry(Now.AddMinutes(1));

        Assert.Equal(MeetLinkRequestState.Pending, request.State);
        Assert.Equal(0, request.AttemptCount);
        Assert.Null(request.LastError);
    }

    [Fact]
    public void Retry_OfAWishThatIsNotFailed_IsRefused()
    {
        var pending = NewRequest();
        var ready = NewRequest();
        ready.MarkReady(Now);

        Assert.Equal("meet_link_request.not_failed", Assert.Throws<InvalidOperationException>(() => pending.Retry(Now)).Message);
        Assert.Equal("meet_link_request.not_failed", Assert.Throws<InvalidOperationException>(() => ready.Retry(Now)).Message);
    }

    [Fact]
    public void TheStateOrdinalsAreFrozen_BecauseTheyArePersisted()
    {
        Assert.Equal(0, (int)MeetLinkRequestState.Pending);
        Assert.Equal(1, (int)MeetLinkRequestState.Ready);
        Assert.Equal(2, (int)MeetLinkRequestState.Failed);
    }
}
