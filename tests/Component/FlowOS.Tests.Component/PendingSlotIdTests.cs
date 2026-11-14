// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-406 (#10259) — the id the NEXT single class on this circuit is born with: reserved by the page, taken once by the create call, never left over.
public sealed class PendingSlotIdTests
{
    [Fact]
    public void ATakenReservation_IsGivenOnce_AndThenIsGone()
    {
        var pending = new PendingSlotId();
        var id = Guid.NewGuid();

        pending.Reserve(id);

        Assert.Equal(id, pending.Take());
        Assert.Null(pending.Take());
    }

    [Fact]
    public void WithNothingReserved_NothingIsTaken_AndALaterReservationReplacesAnEarlierOne()
    {
        var pending = new PendingSlotId();
        Assert.Null(pending.Take());

        var later = Guid.NewGuid();
        pending.Reserve(Guid.NewGuid());
        pending.Reserve(later);

        Assert.Equal(later, pending.Take());
    }
}
