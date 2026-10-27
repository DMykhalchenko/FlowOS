// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #8666 — these enums are stored as integers (AttendanceDbContextModelSnapshot), so a reorder or an
// insertion silently relabels rows already in the database. Each number is pinned here.
public class PersistedEnumOrdinalTests
{
    [Fact]
    public void PartFulfilment_KeepsPersistedValues()
    {
        Assert.Equal(0, (int)PartFulfilment.Pending);
        Assert.Equal(1, (int)PartFulfilment.Present);
        Assert.Equal(2, (int)PartFulfilment.NotFulfilled);
        Assert.Equal(3, Enum.GetValues<PartFulfilment>().Length);
    }

    [Fact]
    public void CommitKind_KeepsPersistedValues()
    {
        Assert.Equal(0, (int)CommitKind.Booked);
        Assert.Equal(1, (int)CommitKind.WalkIn);
        Assert.Equal(2, (int)CommitKind.HostAnchor);
        Assert.Equal(3, Enum.GetValues<CommitKind>().Length);
    }

    [Fact]
    public void ActRole_KeepsPersistedValues()
    {
        Assert.Equal(0, (int)ActRole.Host);
        Assert.Equal(1, (int)ActRole.Teacher);
        Assert.Equal(2, (int)ActRole.Student);
        Assert.Equal(3, Enum.GetValues<ActRole>().Length);
    }

    [Fact]
    public void TrustSentiment_KeepsPersistedValues()
    {
        Assert.Equal(0, (int)TrustSentiment.Strengthened);
        Assert.Equal(1, (int)TrustSentiment.Weakened);
        Assert.Equal(2, Enum.GetValues<TrustSentiment>().Length);
    }
}
