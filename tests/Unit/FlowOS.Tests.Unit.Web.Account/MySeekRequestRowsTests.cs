using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Relationships;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// «Мої запити» (#12147, board MySeekRequests): which group a request falls in — «Діють» (and «закінчується» in its last three days),
// «Завершені» as «зʼявилось заняття» or «згасло» — or none.
public sealed class MySeekRequestRowsTests
{
    private static readonly DateTimeOffset Sent = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly SeekWhen Evening = new(SeekDays.Monday, PartsOfDay.Evening, null);
    private readonly PlatformActorId _teacher = PlatformActorId.New();

    private SessionInterestRequest Seek(bool addressed = false) =>
        SessionInterestRequest.Seek(PlatformActorId.New(), addressed ? _teacher : null, Evening, SessionFormat.Group, null, null, Sent);

    [Fact]
    public void AnOpenRequest_WithMoreThanThreeDaysLeft_IsLive() =>
        Assert.Equal((MySeekRequestState.Live, (DateTimeOffset?)null), MySeekRequestRows.Classify(Seek(), Sent.AddDays(26)));

    [Fact]
    public void AnOpenRequest_InItsLastThreeDays_IsEnding() =>
        Assert.Equal(MySeekRequestState.Ending, MySeekRequestRows.Classify(Seek(), Sent.AddDays(27))!.Value.State);

    [Fact]
    public void AnOpenRequest_PastItsThirtyDaysButNotSwept_HasFadedOnTheDayItRanOut()
    {
        var request = Seek();

        Assert.Equal((MySeekRequestState.Faded, request.ExpiresAtUtc), MySeekRequestRows.Classify(request, Sent.AddDays(31)));
    }

    [Fact]
    public void ARequestClosedByABooking_CountsAsAClassHavingAppeared()
    {
        var request = Seek();
        request.CloseByBooking(Guid.NewGuid(), Sent.AddDays(2));

        Assert.Equal(MySeekRequestState.SessionAppeared, MySeekRequestRows.Classify(request, Sent.AddDays(3))!.Value.State);
    }

    [Fact]
    public void AnExpiredRequest_HasFadedWhenTheSweepClosedIt()
    {
        var request = Seek();
        request.Expire(Sent.AddDays(30).AddHours(2));

        Assert.Equal((MySeekRequestState.Faded, Sent.AddDays(30).AddHours(2)), MySeekRequestRows.Classify(request, Sent.AddDays(40)));
    }

    // D52-X63q (5): the teacher's «Підтвердити» keeps a dateless request open, with or without the session the teacher then saves;
    // only a booking of a class closes it.
    [Fact]
    public void AConfirmedRequest_StaysLive_WithOrWithoutTheTeachersSession()
    {
        var linked = Seek(addressed: true);
        linked.Acknowledge(Sent.AddDays(1));
        linked.LinkSession(Guid.NewGuid(), Sent.AddDays(2));
        var unlinked = Seek(addressed: true);
        unlinked.Acknowledge(Sent.AddDays(1));

        Assert.Equal(MySeekRequestState.Live, MySeekRequestRows.Classify(linked, Sent.AddDays(3))!.Value.State);
        Assert.Equal(MySeekRequestState.Live, MySeekRequestRows.Classify(unlinked, Sent.AddDays(3))!.Value.State);
        linked.CloseByBooking(Guid.NewGuid(), Sent.AddDays(4));
        Assert.Equal(MySeekRequestState.SessionAppeared, MySeekRequestRows.Classify(linked, Sent.AddDays(5))!.Value.State);
    }

    [Fact]
    public void ADeclinedRequest_IsNotListed()
    {
        var request = Seek(addressed: true);
        request.Decline(Sent.AddDays(1));

        Assert.Null(MySeekRequestRows.Classify(request, Sent.AddDays(2)));
    }

    // D52-X63z (#12806) — a space that declined is named among the finished; a teacher's decline has no board and stays unlisted (above).
    [Fact]
    public void ARequestASpaceDeclined_IsAmongTheFinished()
    {
        var request = SessionInterestRequest.Seek(
            PlatformActorId.New(), null, new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null), SessionInterestRequest.DefaultFormat, null, new TenantId(Guid.NewGuid()), Sent);
        request.DeclineBySpace(Sent.AddDays(1));

        Assert.Equal(MySeekRequestState.DeclinedBySpace, MySeekRequestRows.Classify(request, Sent.AddDays(2))!.Value.State);
    }

    [Theory]
    [InlineData("Марія Бондар", "Марія Б.")]
    [InlineData("Марія Олена бондар", "Марія Б.")]
    [InlineData("Марія", "Марія")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void ShortName_IsTheFirstNameAndTheInitialOfTheLast(string? name, string? expected) =>
        Assert.Equal(expected, MySeekRequestRows.ShortName(name));
}
