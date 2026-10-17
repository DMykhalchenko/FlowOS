// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// DEC-364 / #7393 slice 2 — the aggregate has the shape of a sometimes-tenant-owned type, and every occurrence that exists today still answers
// for its tenant exactly as before.
public sealed class ActOccurrenceTenantShapeTests
{
    [Fact]
    public void AnOccurrence_IsSometimesTenantOwned_NotAlwaysTenantOwned()
    {
        Assert.True(typeof(INullableTenantOwned).IsAssignableFrom(typeof(ActOccurrence)));
        Assert.False(typeof(ITenantOwned).IsAssignableFrom(typeof(ActOccurrence)));
    }

    [Fact]
    public void AnOpenedOccurrence_StillAnswersForItsTenant_ThroughBothViews()
    {
        var tenant = TenantId.New();

        var occurrence = ActOccurrence.Open(
            tenant, SlotId.New(), TrustSubjectRef.From(PlatformActorId.New()), DateTimeOffset.UtcNow.AddHours(1));

        Assert.Equal(tenant, occurrence.TenantId);
        Assert.Equal(tenant, occurrence.TenantIdOrNull);
        Assert.Equal(tenant, ((INullableTenantOwned)occurrence).TenantId);
    }
}
