using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Integration.Attendance.Domain;

public sealed class AttendanceTenantIsolationIntegrationTests
{
    [Fact] public void TenantAccess_MatchingTenant_AllowsFlow() { var t = TenantId.New(); var acc = new ScopedTenantContextAccessor(); using var _ = acc.BeginScope(TenantScope.ForTenant(t)); var r = AttendanceRecord.Create(t, BookingId.New(), new ClientId(Guid.NewGuid())); TenantScopeGuard.EnsureTenantAccess(acc, r); Assert.True(r.MarkPresent()); Assert.False(r.MarkPresent()); }
    [Fact] public void TenantAccess_MismatchedTenant_Throws() { var owner = TenantId.New(); var other = TenantId.New(); var acc = new ScopedTenantContextAccessor(); using var _ = acc.BeginScope(TenantScope.ForTenant(other)); var r = AttendanceRecord.Create(owner, BookingId.New(), new ClientId(Guid.NewGuid())); var ex = Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(acc, r)); Assert.Equal(TenantScopeViolationException.DefaultErrorCode, ex.ErrorCode); }
}
