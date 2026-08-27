using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Scheduling;
using Xunit;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Tests.Component;

// #3111 — who may see a class's sign-up list WITH contacts. Owner ruling (2026-07-20): the host of the
// tenant always; the class's instructor for their own class only; nobody else.
//
// Tested as a rule rather than through a rendered step on purpose. #2523's ownership gate was inert for
// months (#2719) because it compared a studio-instructor row id to a PlatformActorId — a comparison that
// could never be true for anyone — and nothing failed: the key simply never appeared. A test asserting
// "the step is not rendered" passes identically when the gate works and when it can never open.
public sealed class SignUpVisibilityTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid OtherTenant = Guid.NewGuid();
    private static readonly Guid Instructor = Guid.NewGuid();

    private static EventDetailDto Slot(Guid? instructorActorId = null) => new(
        SlotId: Guid.NewGuid(),
        Title: "Ранкова Hatha",
        StartUtc: DateTimeOffset.UtcNow.AddDays(1),
        EndUtc: DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
        Owner: SlotOwner.Studio(new TenantId(Tenant)),
        TenantId: Tenant,
        InstructorDisplayName: "Олена",
        InstructorActorId: instructorActorId,
        Capacity: 8,
        Status: "BookingOpen",
        HallName: null);

    private static ClaimsPrincipal Viewer(Guid actorId, string? role = null, Guid? tenantId = null)
    {
        var claims = new List<Claim> { new(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, actorId.ToString()) };
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        if (tenantId is not null) claims.Add(new Claim("tenant_id", tenantId.Value.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    [Fact]
    public void HostOfThisTenant_MaySee()
    {
        Assert.True(SignUpVisibility.MayView(Slot(), Viewer(Guid.NewGuid(), FlowOSRoles.Host, Tenant)));
    }

    [Fact]
    public void InstructorOfThisClass_MaySee()
    {
        Assert.True(SignUpVisibility.MayView(Slot(Instructor), Viewer(Instructor)));
    }

    [Fact]
    public void InstructorOfAnotherClass_MayNot()
    {
        // The ruling is per-CLASS, not per-studio: a teacher reaches the room in front of them tomorrow
        // without accumulating the studio's client book one substitution at a time.
        Assert.False(SignUpVisibility.MayView(Slot(Instructor), Viewer(Guid.NewGuid(), FlowOSRoles.Teacher, Tenant)));
    }

    [Fact]
    public void HostOfAnotherTenant_MayNot()
    {
        Assert.False(SignUpVisibility.MayView(Slot(), Viewer(Guid.NewGuid(), FlowOSRoles.Host, OtherTenant)));
    }

    [Fact]
    public void HostRoleWithNoTenantClaim_MayNot()
    {
        // Both halves are required. A Host role with no tenant named is not the host OF THIS studio.
        Assert.False(SignUpVisibility.MayView(Slot(), Viewer(Guid.NewGuid(), FlowOSRoles.Host)));
    }

    [Fact]
    public void AStudent_MayNot()
    {
        Assert.False(SignUpVisibility.MayView(Slot(Instructor), Viewer(Guid.NewGuid())));
    }

    [Fact]
    public void AnAnonymousViewer_MayNot()
    {
        Assert.False(SignUpVisibility.MayView(Slot(Instructor), new ClaimsPrincipal(new ClaimsIdentity())));
    }

    [Fact]
    public void AClassWithNoNamedInstructor_DoesNotOpenToEveryone()
    {
        // The guard that would have been easy to get wrong: with InstructorActorId null, a comparison
        // written as `slot.InstructorActorId == actorId` on two nullables is false for a real actor —
        // but a viewer whose own actor id failed to parse must not slip through by matching null to null.
        var noInstructor = Slot(instructorActorId: null);
        Assert.False(SignUpVisibility.MayView(noInstructor, Viewer(Guid.NewGuid())));
        Assert.False(SignUpVisibility.MayView(noInstructor, new ClaimsPrincipal(new ClaimsIdentity())));
    }
}
