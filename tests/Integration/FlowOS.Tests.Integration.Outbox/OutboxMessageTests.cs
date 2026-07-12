using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// The outbox row's own bookkeeping — no database needed, so these run in the ordinary gate while the
// atomicity and drain suites (which genuinely need PostgreSQL) run behind RequiresContainer.
//
// They also keep this project from having ZERO tests under the CI filter, which `dotnet test` reports
// as a failure ("No test matches the given testcase filter"). The fix for that is a real test, not a
// placeholder: what a row claims about itself is exactly what the drain's honesty rests on.
public sealed class OutboxMessageTests
{
    private static OutboxMessage NewMessage() =>
        OutboxMessage.For(new TenantId(Guid.NewGuid()), "Some.Event", "{}", DateTimeOffset.UtcNow);

    [Fact]
    public void ANewMessage_IsUnhandled_AndHasNotBeenAttempted()
    {
        var message = NewMessage();

        Assert.Null(message.HandledAtUtc);
        Assert.Equal(0, message.Attempts);
        Assert.Null(message.LastError);
    }

    [Fact]
    public void APlatformScopedEvent_MayCarryNoTenant()
    {
        var message = OutboxMessage.For(null, "Some.PlatformEvent", "{}", DateTimeOffset.UtcNow);

        Assert.Null(message.TenantId);
    }

    // A failure must leave BOTH a count and a reason on the row. An event that stops being retried
    // without saying why is indistinguishable from one nobody ever wanted — and the drain skips it
    // either way.
    [Fact]
    public void AFailure_RecordsTheAttemptAndTheReason()
    {
        var message = NewMessage();

        message.MarkFailed("boom");
        message.MarkFailed("boom again");

        Assert.Equal(2, message.Attempts);
        Assert.Equal("boom again", message.LastError);
        Assert.Null(message.HandledAtUtc);  // a failure never looks like delivery
    }

    [Fact]
    public void BeingHandled_ClearsTheLastError_SoAPastFailureIsNotReadAsACurrentOne()
    {
        var message = NewMessage();
        message.MarkFailed("transient");

        var now = DateTimeOffset.UtcNow;
        message.MarkHandled(now);

        Assert.Equal(now, message.HandledAtUtc);
        Assert.Null(message.LastError);
        Assert.Equal(1, message.Attempts);  // the attempt happened; the record of it stays
    }

    [Fact]
    public void TheDomainsMoment_IsKept_NotTheMomentTheRowWasBuilt()
    {
        var occurred = DateTimeOffset.UtcNow.AddMinutes(-7);

        var message = OutboxMessage.For(new TenantId(Guid.NewGuid()), "Some.Event", "{}", occurred);

        Assert.Equal(occurred, message.OccurredAtUtc);
    }
}
