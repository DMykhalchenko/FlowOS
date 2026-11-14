// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

public sealed class ZoomMeetingRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private static ZoomMeetingRequest NewRequest() => ZoomMeetingRequest.Begin(PlatformActorId.New(), Guid.NewGuid(), Now);

    [Fact]
    public void Begin_StartsRequested_WithA12HexTokenAtTheStartOfTheAgenda()
    {
        var request = NewRequest();

        Assert.Equal(ZoomMeetingRequestStatus.Requested, request.Status);
        Assert.Equal(12, request.Token.Length);
        Assert.All(request.Token, c => Assert.True(Uri.IsHexDigit(c)));
        Assert.StartsWith("FlowOS ", request.AgendaToken, StringComparison.Ordinal);
        Assert.EndsWith(request.Token, request.AgendaToken, StringComparison.Ordinal);
    }

    [Fact]
    public void Begin_GivesEveryRequestItsOwnToken()
    {
        Assert.NotEqual(NewRequest().Token, NewRequest().Token);
    }

    [Fact]
    public void Begin_RefusesAnEmptySlotId()
    {
        Assert.Throws<InvalidOperationException>(() => ZoomMeetingRequest.Begin(PlatformActorId.New(), Guid.Empty, Now));
    }

    [Fact]
    public void MarkCreated_RecordsTheMeetingAndLink()
    {
        var request = NewRequest();

        request.MarkCreated(8123456789L, "https://example.com/j/8123456789", Now.AddSeconds(2));

        Assert.Equal(ZoomMeetingRequestStatus.Created, request.Status);
        Assert.Equal(8123456789L, request.MeetingId);
        Assert.Equal("https://example.com/j/8123456789", request.JoinUrl);
    }

    [Fact]
    public void MarkCreated_AfterUnknown_IsHowARecoveredMeetingIsAdopted()
    {
        var request = NewRequest();
        request.MarkUnknown(Now.AddSeconds(30));

        request.MarkCreated(1, "https://example.com/j/1", Now.AddMinutes(1));

        Assert.Equal(ZoomMeetingRequestStatus.Created, request.Status);
    }

    [Fact]
    public void MarkCreated_TwiceIsRefused_SoOneRequestNeverHoldsTwoMeetings()
    {
        var request = NewRequest();
        request.MarkCreated(1, "https://example.com/j/1", Now);

        Assert.Throws<InvalidOperationException>(() => request.MarkCreated(2, "https://example.com/j/2", Now));
    }

    [Fact]
    public void Failed_CanBeRetried_ButCreatedCannotBeFailed()
    {
        var request = NewRequest();
        request.MarkFailed("http_400", Now);
        Assert.Equal("http_400", request.FailureCode);

        request.Retry(Now.AddMinutes(1));
        Assert.Equal(ZoomMeetingRequestStatus.Requested, request.Status);
        Assert.Null(request.FailureCode);

        request.MarkCreated(1, "https://example.com/j/1", Now);
        Assert.Throws<InvalidOperationException>(() => request.MarkFailed("x", Now));
    }

    [Fact]
    public void Retry_IsOnlyForAFailedRequest()
    {
        Assert.Throws<InvalidOperationException>(() => NewRequest().Retry(Now));
    }

    [Fact]
    public void MarkDeleted_IsOnlyForACreatedMeeting()
    {
        var request = NewRequest();
        Assert.Throws<InvalidOperationException>(() => request.MarkDeleted(Now));

        request.MarkCreated(1, "https://example.com/j/1", Now);
        request.MarkDeleted(Now.AddMinutes(1));

        Assert.Equal(ZoomMeetingRequestStatus.Deleted, request.Status);
    }
}
