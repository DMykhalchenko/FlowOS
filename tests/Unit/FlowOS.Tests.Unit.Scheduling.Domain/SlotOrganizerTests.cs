// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// DEC-249 item 6 (#7421) — the organiser of a class (Self | OwnSpace | HostStudio) decides the owner, the
// payment recipient and whose Pro limits apply (D21-O2). These tests pin: the organiser resolves to the
// right owner, the two are stored coherently, a foreign-studio organiser is refused in #7421 (it is a
// hosting request, DEC-249 D21-K1), and every pre-#7421 slot derives a correct organiser from its owner.
public sealed class SlotOrganizerTests
{
    private static readonly HallId Space = HallId.New();

    private static TimeRange ValidRange() =>
        new(DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2));

    // The pure VO: the organiser IS the owner. OwnSpace and HostStudio both resolve to the same Studio owner
    // — the distinction is why the organiser is stored as well as the owner, not instead of it.
    [Fact]
    public void ResolveOwner_MapsEachKindToItsOwner()
    {
        var actor = PlatformActorId.New();
        var studio = TenantId.New();

        Assert.Equal(SlotOwner.Practitioner(actor), SlotOrganizer.Self(actor).ResolveOwner());
        Assert.Equal(SlotOwner.Studio(studio), SlotOrganizer.OwnSpace(studio).ResolveOwner());
        Assert.Equal(SlotOwner.Studio(studio), SlotOrganizer.HostStudio(studio).ResolveOwner());
    }

    [Fact]
    public void Create_WithSelfOrganiser_IsOwnedByThePractitioner()
    {
        var actor = PlatformActorId.New();

        var slot = ScheduleSlot.Create(
            tenantId: null, "Solo Session", ValidRange(), 1, "Hatha", hallId: null,
            location: "Park", organisedBy: SlotOrganizer.Self(actor));

        Assert.Equal(SlotOwner.Practitioner(actor), slot.Owner);
        Assert.Equal(SlotOrganizer.Self(actor), slot.Organizer);
    }

    [Fact]
    public void Create_WithOwnSpaceOrganiser_IsOwnedByThatStudio()
    {
        var studio = TenantId.New();

        var slot = ScheduleSlot.Create(
            studio, "Morning Yoga", ValidRange(), 10, "Hatha", Space,
            organisedBy: SlotOrganizer.OwnSpace(studio));

        Assert.Equal(SlotOwner.Studio(studio), slot.Owner);
        Assert.Equal(SlotOrganizer.OwnSpace(studio), slot.Organizer);
    }

    // OwnSpace names the teacher's own studio, so it must BE the venue — a Studio owner is coherent only with
    // its own tenant (SlotOwner.IsCoherentWith). The reused key is deliberate: the organiser is the owner.
    [Fact]
    public void Create_WithOwnSpaceOfADifferentStudioThanTheVenue_IsRefused()
    {
        var venue = TenantId.New();
        var otherStudio = TenantId.New();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(
                venue, "Morning Yoga", ValidRange(), 10, "Hatha", Space,
                organisedBy: SlotOrganizer.OwnSpace(otherStudio)));

        Assert.Equal("schedule.slot_owner_tenant_mismatch", ex.Message);
    }

    // DEC-249 D21-K1 — a class organised BY a foreign studio is a hosting request with its own confirmation
    // lifecycle (SlotHostingRequest), not a slot minted here. #7421 defines the kind but refuses it at the door.
    [Fact]
    public void Create_WithHostStudioOrganiser_IsRefused_AsAHostingRequest()
    {
        var host = TenantId.New();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(
                host, "Guest Class", ValidRange(), 10, "Hatha", Space,
                organisedBy: SlotOrganizer.HostStudio(host)));

        Assert.Equal("schedule.hosting_request_required", ex.Message);
    }

    [Fact]
    public void CreateDraft_WithHostStudioOrganiser_IsRefused_AsAHostingRequest()
    {
        var host = TenantId.New();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.CreateDraft(host, "Guest Class", organisedBy: SlotOrganizer.HostStudio(host)));

        Assert.Equal("schedule.hosting_request_required", ex.Message);
    }

    // The organiser is authoritative, so an explicitly supplied owner that disagrees is a caller who lost the
    // choice — refused, not silently resolved to one or the other.
    [Fact]
    public void Create_WithOrganiserAndAConflictingOwner_IsRefused()
    {
        var studio = TenantId.New();
        var actor = PlatformActorId.New();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(
                studio, "Morning Yoga", ValidRange(), 10, "Hatha", Space,
                ownedBy: SlotOwner.Studio(studio),
                organisedBy: SlotOrganizer.Self(actor)));

        Assert.Equal("schedule.organiser_owner_mismatch", ex.Message);
    }

    // default(SlotOrganizer) is what an uninitialised field or a deserialised empty row reads as; the door
    // refuses it rather than minting a slot whose organiser was never chosen (mirrors slot_owner_required).
    [Fact]
    public void Create_WithADefaultOrganiser_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(
                TenantId.New(), "Morning Yoga", ValidRange(), 10, "Hatha", Space,
                organisedBy: default(SlotOrganizer)));

        Assert.Equal("schedule.slot_organiser_required", ex.Message);
    }

    // Every slot that predates #7421 named no organiser: a studio owner organises its own space, a
    // practitioner owner organises personally. This is what the migration backfill writes, in code.
    [Fact]
    public void Create_WithNoOrganiser_DerivesItFromTheOwner()
    {
        var studio = TenantId.New();
        var venue = TenantId.New();
        var actor = PlatformActorId.New();

        var studioSlot = ScheduleSlot.Create(studio, "Morning Yoga", ValidRange(), 10, "Hatha", Space);
        Assert.Equal(SlotOrganizer.OwnSpace(studio), studioSlot.Organizer);

        var practitionerSlot = ScheduleSlot.Create(
            venue, "Morning Yoga", ValidRange(), 10, "Hatha", Space,
            ownedBy: SlotOwner.Practitioner(actor));
        Assert.Equal(SlotOrganizer.Self(actor), practitionerSlot.Organizer);
    }

    // Tenant isolation / DEC-094 rule 7: «особисто» in a studio's rented hall keeps the money and the Pro
    // limits with the TEACHER — the owner is the practitioner, never the venue's studio, even though the
    // venue's TenantId is set. A Studio owner would route the class's payment to the landlord.
    [Fact]
    public void Create_SelfOrganiserInARentedHall_IsOwnedByThePractitioner_NotTheVenueStudio()
    {
        var venue = TenantId.New();
        var actor = PlatformActorId.New();

        var slot = ScheduleSlot.Create(
            venue, "Rented Hall Class", ValidRange(), 10, "Hatha", Space,
            organisedBy: SlotOrganizer.Self(actor));

        Assert.Equal(SlotOwner.Practitioner(actor), slot.Owner);
        Assert.Equal(SlotOrganizer.Self(actor), slot.Organizer);
        Assert.Equal(venue, slot.TenantId);
    }

    [Fact]
    public void CreateDraft_WithOwnSpaceOrganiser_IsADraftOwnedByThatStudio()
    {
        var studio = TenantId.New();

        var slot = ScheduleSlot.CreateDraft(studio, "Untitled", organisedBy: SlotOrganizer.OwnSpace(studio));

        Assert.Equal(ScheduleSlotStatus.Draft, slot.Status);
        Assert.True(slot.CreationPending);
        Assert.Equal(SlotOwner.Studio(studio), slot.Owner);
        Assert.Equal(SlotOrganizer.OwnSpace(studio), slot.Organizer);
    }

    [Fact]
    public void CreateDraft_WithSelfOrganiser_IsOwnedByThePractitioner()
    {
        var actor = PlatformActorId.New();

        var slot = ScheduleSlot.CreateDraft(tenantId: null, "Untitled", organisedBy: SlotOrganizer.Self(actor));

        Assert.Equal(SlotOwner.Practitioner(actor), slot.Owner);
        Assert.Equal(SlotOrganizer.Self(actor), slot.Organizer);
    }

    // #7422 / DEC-249 D21-K1 — CreateHostedClass is the ONE door that accepts a HostStudio organiser (every
    // other door refuses it, above): the studio owns and is paid, the visiting teacher is recorded for
    // attribution, and no studio-local instructor row is implied. Reached only after a SlotHostingRequest is
    // confirmed.
    [Fact]
    public void CreateHostedClass_IsOwnedByTheStudio_OrganisedByHostStudio_AndRecordsTheTeacher()
    {
        var host = TenantId.New();
        var teacher = PlatformActorId.New();

        var slot = ScheduleSlot.CreateHostedClass(
            host, teacher, "Guest Class", ValidRange(), 10, "Hatha", Space, hallCapacity: 20,
            priceKopecks: null, description: null, coverImageUrl: null, ScheduleEventType.Class,
            location: null, byInvitation: false, ClassFormat.InPerson, meetingLink: null,
            PaymentTerms.Default, DateTimeOffset.UtcNow);

        Assert.Equal(SlotOwner.Studio(host), slot.Owner);
        Assert.Equal(SlotOrganizer.HostStudio(host), slot.Organizer);
        Assert.Equal(teacher, slot.OrganisingTeacherActorId);
        Assert.Null(slot.InstructorId);
        Assert.Equal(ScheduleSlotStatus.Draft, slot.Status);
    }

    [Fact]
    public void CreateHostedClass_WithStartInThePast_IsRefused()
    {
        var now = DateTimeOffset.UtcNow;
        var past = new TimeRange(now.AddHours(-2), now.AddHours(-1));

        var ex = Assert.Throws<InvalidOperationException>(() => ScheduleSlot.CreateHostedClass(
            TenantId.New(), PlatformActorId.New(), "Guest Class", past, 10, "Hatha", Space, hallCapacity: 20,
            priceKopecks: null, description: null, coverImageUrl: null, ScheduleEventType.Class,
            location: null, byInvitation: false, ClassFormat.InPerson, meetingLink: null,
            PaymentTerms.Default, now));

        Assert.Equal("schedule.slot_start_in_past", ex.Message);
    }

    [Fact]
    public void CreateHostedClass_WithEmptyTeacher_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => ScheduleSlot.CreateHostedClass(
            TenantId.New(), new PlatformActorId(Guid.Empty), "Guest Class", ValidRange(), 10, "Hatha", Space,
            hallCapacity: 20, priceKopecks: null, description: null, coverImageUrl: null, ScheduleEventType.Class,
            location: null, byInvitation: false, ClassFormat.InPerson, meetingLink: null,
            PaymentTerms.Default, DateTimeOffset.UtcNow));

        Assert.Equal("schedule.hosted_class_teacher_required", ex.Message);
    }
}
