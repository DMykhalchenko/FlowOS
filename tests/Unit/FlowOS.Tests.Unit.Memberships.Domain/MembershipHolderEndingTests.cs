// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// D52-X44 (#13219) — the holder is told at 1–2 visits or 3 days, later than the studio's own list.
public sealed class MembershipHolderEndingTests
{
    private static readonly DateTimeOffset Until = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(3, 4, false)]
    [InlineData(2, 4, true)]
    [InlineData(8, 4, false)]
    [InlineData(8, 3, true)]
    public void TheHolder_IsToldAtTwoVisits_OrThreeDaysLeft(int visits, int daysLeft, bool ending)
    {
        var membership = Membership.Create(TenantId.New(), MembershipClientId.New(), "Базовий", visits, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), Until);
        var today = DateOnly.FromDateTime(Until.UtcDateTime).AddDays(-daysLeft);

        Assert.Equal(ending, membership.IsEndingForHolderOn(today));
    }
}
