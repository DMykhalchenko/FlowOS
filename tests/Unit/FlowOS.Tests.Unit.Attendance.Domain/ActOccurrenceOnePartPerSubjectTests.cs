// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// INV-ACT-012 (#8659, AUD-ATT-005 / AUD-ATT-007) — one part per subject per occurrence.
public sealed class ActOccurrenceOnePartPerSubjectTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static ActOccurrence AnOpenClass(TrustSubjectRef host)
        => ActOccurrence.Open(TenantId.New(), SlotId.New(), host, Now.AddHours(1));

    [Fact]
    public void Control_RecordPartNotFulfilled_OnAPendingPart_ConvertsInPlace()
    {
        var host = ASubject();
        var occ = AnOpenClass(host);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);

        occ.RecordPartNotFulfilled(host, ActRole.Student, student);

        var part = Assert.Single(occ.Parts, p => p.Subject == student);
        Assert.Equal(PartFulfilment.NotFulfilled, part.Fulfilment);
    }

    [Fact]
    public void ExpectPart_ForTheHost_AsAStudent_IsRefused()
    {
        var host = ASubject();
        var occ = AnOpenClass(host);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.ExpectPart(ActRole.Student, host));

        Assert.Equal("act.subject_already_holds_role", ex.Message);
    }

    [Fact]
    public void ExpectPart_ForTheSameStudentTwice_LaysOnePart()
    {
        var occ = AnOpenClass(ASubject());
        var student = ASubject();

        occ.ExpectPart(ActRole.Student, student);
        occ.ExpectPart(ActRole.Student, student);

        Assert.Single(occ.Parts, p => p.Subject == student);
    }

    [Fact]
    public void ExpectPart_ForAStudentAlreadyPresent_LeavesThePartPresent()
    {
        var host = ASubject();
        var occ = AnOpenClass(host);
        var student = ASubject();
        occ.RecordStudentPresent(student, host, CommitKind.Booked);

        occ.ExpectPart(ActRole.Student, student);

        Assert.Equal(PartFulfilment.Present, Assert.Single(occ.Parts, p => p.Subject == student).Fulfilment);
    }

    [Fact]
    public void RecordPartNotFulfilled_ForAStudentAlreadyPresent_DoesNotLayASecondPart()
    {
        var host = ASubject();
        var occ = AnOpenClass(host);
        var student = ASubject();
        occ.RecordStudentPresent(student, host, CommitKind.Booked);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordPartNotFulfilled(host, ActRole.Student, student));

        Assert.Equal("act.part_already_present", ex.Message);
        Assert.Equal(PartFulfilment.Present, Assert.Single(occ.Parts, p => p.Subject == student).Fulfilment);
    }

    [Fact]
    public void RecordPartNotFulfilled_Twice_ForTheSameAbsentStudent_IsIdempotent()
    {
        var host = ASubject();
        var occ = AnOpenClass(host);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);
        occ.RecordPartNotFulfilled(host, ActRole.Student, student);
        occ.ClearDomainEvents();

        occ.RecordPartNotFulfilled(host, ActRole.Student, student);

        Assert.Equal(PartFulfilment.NotFulfilled, Assert.Single(occ.Parts, p => p.Subject == student).Fulfilment);
        Assert.Empty(occ.DomainEvents);
    }

    [Fact]
    public void RecordPartNotFulfilled_ForTheHost_AsAStudent_IsRefused()
    {
        var host = ASubject();
        var occ = AnOpenClass(host);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordPartNotFulfilled(host, ActRole.Student, host));

        Assert.Equal("act.subject_already_holds_role", ex.Message);
    }

    [Fact]
    public void RecordTeacherPresent_ForATeacherTheHostRuledAbsent_DoesNotLayASecondPart()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = AnOpenClass(host);
        occ.ExpectPart(ActRole.Teacher, teacher);
        occ.RecordPartNotFulfilled(host, ActRole.Teacher, teacher);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordTeacherPresent(teacher, host));

        Assert.Equal("act.part_already_exists", ex.Message);
        Assert.Equal(PartFulfilment.NotFulfilled, Assert.Single(occ.Parts, p => p.Subject == teacher).Fulfilment);
    }
}
