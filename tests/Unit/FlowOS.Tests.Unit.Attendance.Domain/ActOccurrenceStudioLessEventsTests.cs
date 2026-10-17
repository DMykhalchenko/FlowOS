// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// DEC-364 / #7393 slice 3 — an occurrence of a class with no studio lives its whole life without throwing on the tenant it does not have, and every
// event it raises says so (a null tenant) instead of failing or naming some other one. Nothing opens such an occurrence yet (slice 4); this is what makes
// that safe to do.
public sealed class ActOccurrenceStudioLessEventsTests
{
    private static readonly TrustSubjectRef Teacher = TrustSubjectRef.From(PlatformActorId.New());
    private static readonly TrustSubjectRef Student = TrustSubjectRef.From(PlatformActorId.New());

    private static ActOccurrence OpenStudioLess(TrustSubjectRef? conductor = null) =>
        ActOccurrence.Open(null, SlotId.New(), Teacher, DateTimeOffset.UtcNow.AddHours(1), "Hatha", conductor);

    private static ActOccurrence Sealed()
    {
        var occurrence = OpenStudioLess();
        occurrence.RecordStudentPresent(Student, Teacher, CommitKind.Booked);
        occurrence.SealOnTimeout(new AlwaysAssembled());
        return occurrence;
    }

    [Fact]
    public void AnOccurrenceWithNoStudio_OpensWithAnEventThatNamesNoTenant()
    {
        var occurrence = OpenStudioLess(conductor: Teacher);

        var opened = Assert.IsType<ActOccurrenceOpened>(Assert.Single(occurrence.DomainEvents));

        Assert.Null(opened.TenantId);
        Assert.Null(occurrence.TenantIdOrNull);
        Assert.Equal(Teacher, opened.Conductor);
    }

    [Fact]
    public void ItsWholeLife_RaisesEventsWithNoTenant_AndNeverThrowsOnTheTenantItDoesNotHave()
    {
        var closing = OpenStudioLess();
        closing.AdvanceToClosing(closing.ExpectedEndAt.AddMinutes(1));
        Assert.Null(Assert.IsType<OccurrenceClosing>(closing.DomainEvents.Last()).TenantId);

        var abandoned = OpenStudioLess();
        abandoned.Abandon("no_show", DateTimeOffset.UtcNow);
        Assert.Null(Assert.IsType<OccurrenceAbandoned>(abandoned.DomainEvents.Last()).TenantId);

        var sealedOccurrence = Sealed();
        Assert.Null(Assert.Single(sealedOccurrence.DomainEvents.OfType<OccurrenceSealed>()).TenantId);
        Assert.Null(Assert.Single(sealedOccurrence.DomainEvents.OfType<AttendanceMarked>()).TenantId);
    }

    // The account merge walks every open occurrence of the retired person; one with no studio must not abort it.
    [Fact]
    public void ReassigningAParticipantOfAnOccurrenceWithNoStudio_DoesNotThrow_AndTheEventNamesNoTenant()
    {
        var occurrence = OpenStudioLess();
        var retired = TrustSubjectRef.From(PlatformActorId.New());
        var survivor = TrustSubjectRef.From(PlatformActorId.New());
        occurrence.RecordStudentPresent(retired, Teacher, CommitKind.Booked);

        occurrence.ReassignParticipantSubject(retired, survivor);

        Assert.Null(Assert.Single(occurrence.DomainEvents.OfType<ParticipantSubjectReassignedOnMerge>()).TenantId);
    }

    // The tenant-scoped view is still the loud one: a reader that was not made null-aware fails instead of writing under a made-up tenant.
    [Fact]
    public void TheTenantScopedView_StillThrows_ForAnOccurrenceWithNoStudio()
    {
        Assert.Throws<InvalidOperationException>(() => OpenStudioLess().TenantId);
    }

    // The outbox stores each event as System.Text.Json writes it; a null tenant must come back as null, not as an empty tenant and not as an error.
    [Fact]
    public void EachEventWithNoTenant_RoundTripsThroughTheOutboxSerialisation()
    {
        var sealedOccurrence = Sealed();
        var events = new List<object> { OpenStudioLess().DomainEvents.Single() };
        events.AddRange(sealedOccurrence.DomainEvents);

        foreach (var domainEvent in events)
        {
            var json = JsonSerializer.Serialize(domainEvent, domainEvent.GetType());
            var back = JsonSerializer.Deserialize(json, domainEvent.GetType());
            Assert.NotNull(back);
            var tenant = domainEvent.GetType().GetProperty("TenantId")?.GetValue(back);
            if (domainEvent.GetType().GetProperty("TenantId") is not null)
                Assert.Null(tenant);
        }
    }

    [Fact]
    public void AnOccurrenceWithAStudio_StillRaisesEventsThatNameIt()
    {
        var tenant = TenantId.New();
        var occurrence = ActOccurrence.Open(tenant, SlotId.New(), Teacher, DateTimeOffset.UtcNow.AddHours(1));

        Assert.Equal(tenant, Assert.IsType<ActOccurrenceOpened>(Assert.Single(occurrence.DomainEvents)).TenantId);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
