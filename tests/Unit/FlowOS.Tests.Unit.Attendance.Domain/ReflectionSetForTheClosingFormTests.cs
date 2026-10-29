// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// DEC-245 D20-T5/T7/T8 (#7394) — the sheet «Як пройшло?» asks «Чи вплинуло?» only when
// PendingReflectionEdgesFor is not empty, and its rows are exactly that set. These tests pin the four cases the
// sheet relies on, each against a real ActOccurrence. Every instant is ClassEnd or an offset from it; the
// reflection window and the evidence rules read only ExpectedEndAt and the `now` passed in.
public sealed class ReflectionSetForTheClosingFormTests
{
    private static readonly DateTimeOffset ClassEnd = new(2026, 7, 20, 19, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset During = ClassEnd + TimeSpan.FromHours(1);

    private static TrustSubjectRef APerson() => TrustSubjectRef.From(PlatformActorId.New());

    private static TrustSubjectRef ASurrogate() => TrustSubjectRef.From(TenantId.New(), new ClientId(Guid.NewGuid()));

    // A host the conductor never marks: the clock opened the class (#3142), so their part rests Pending.
    private static ActOccurrence AnUnattendedHostClass(TrustSubjectRef host)
        => ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, ClassEnd);

    // ── Case 1 (D20-T8): a Present host person with an account is in the set; no host person, no row ──

    [Fact]
    public void APresentHostPersonWithAnAccount_IsInTheSet_AsTheHostEdge()
    {
        var (host, student) = (APerson(), APerson());
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);

        var edges = occurrence.PendingReflectionEdgesFor(student, During);

        Assert.Contains(new ReflectionEdge(host, ActRole.Host), edges);
    }

    [Fact]
    public void AHostWhoNeverConfirmedBeingThere_HasNoRow()
    {
        var (host, teacher, student) = (APerson(), APerson(), APerson());
        var occurrence = AnUnattendedHostClass(host);
        occurrence.ExpectPart(ActRole.Teacher, teacher);
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);

        var edges = occurrence.PendingReflectionEdgesFor(student, During);

        // The set is not empty — the teacher is in it — so the absence of the host is the rule, not emptiness.
        Assert.Contains(new ReflectionEdge(teacher, ActRole.Teacher), edges);
        Assert.DoesNotContain(edges, e => e.EdgeKind == ActRole.Host);
    }

    [Fact]
    public void AHostRuledAbsent_HasNoRow()
    {
        var (host, teacher, student) = (APerson(), APerson(), APerson());
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.HostResolvePresence(host, PartFulfilment.NotFulfilled, host, ClassEnd);

        var edges = occurrence.PendingReflectionEdgesFor(student, During);

        Assert.Contains(new ReflectionEdge(teacher, ActRole.Teacher), edges);
        Assert.DoesNotContain(edges, e => e.EdgeKind == ActRole.Host);
    }

    [Fact]
    public void TheHostRowAppears_OnceTheHostConfirmsBeingThere()
    {
        var (host, student) = (APerson(), APerson());
        var occurrence = AnUnattendedHostClass(host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        Assert.DoesNotContain(occurrence.PendingReflectionEdgesFor(student, During), e => e.EdgeKind == ActRole.Host);

        occurrence.ConfirmOwnPresence(host, ClassEnd);

        Assert.Contains(new ReflectionEdge(host, ActRole.Host), occurrence.PendingReflectionEdgesFor(student, During));
    }

    // ── Case 2 (D20-T5): two self-attested-only parts give an empty set; a host-marked or corroborated end wakes it ──

    [Fact]
    public void TwoSelfAttestedOnlyParts_GiveAnEmptySet_SoTheSheetDoesNotAsk()
    {
        var (host, teacher, student) = (APerson(), APerson(), APerson());
        var occurrence = AnUnattendedHostClass(host);
        occurrence.ExpectPart(ActRole.Teacher, teacher);
        occurrence.ExpectPart(ActRole.Student, student);
        occurrence.ConfirmOwnPresence(host, ClassEnd);
        occurrence.ConfirmOwnPresence(teacher, ClassEnd);
        occurrence.ConfirmOwnPresence(student, ClassEnd);

        Assert.Empty(occurrence.PendingReflectionEdgesFor(student, During));
        Assert.Empty(occurrence.PendingReflectionEdgesFor(teacher, During));
    }

    [Fact]
    public void AHostMarkedEnd_WakesTheSetOfAPairOfSelfAttestedParts()
    {
        var (host, teacher, student) = (APerson(), APerson(), APerson());
        var occurrence = AnUnattendedHostClass(host);
        occurrence.ExpectPart(ActRole.Teacher, teacher);
        occurrence.ExpectPart(ActRole.Student, student);
        occurrence.ConfirmOwnPresence(teacher, ClassEnd);
        occurrence.ConfirmOwnPresence(student, ClassEnd);
        Assert.Empty(occurrence.PendingReflectionEdgesFor(student, During));

        occurrence.RecordTeacherPresent(teacher, host);

        var edge = Assert.Single(occurrence.PendingReflectionEdgesFor(student, During));
        Assert.Equal(new ReflectionEdge(teacher, ActRole.Teacher), edge);
    }

    [Fact]
    public void ACorroboratedEnd_WakesTheSetOfAPairOfSelfAttestedParts()
    {
        var (host, teacher, student) = (APerson(), APerson(), APerson());
        var occurrence = AnUnattendedHostClass(host);
        occurrence.ExpectPart(ActRole.Teacher, teacher);
        occurrence.ExpectPart(ActRole.Student, student);
        occurrence.ConfirmOwnPresence(student, ClassEnd);
        // The teacher confirmed themselves first, then the host marked them: self-attested AND host-marked.
        occurrence.ConfirmOwnPresence(teacher, ClassEnd);
        occurrence.HostResolvePresence(teacher, PartFulfilment.Present, host, ClassEnd);

        var edge = Assert.Single(occurrence.PendingReflectionEdgesFor(student, During));
        Assert.Equal(new ReflectionEdge(teacher, ActRole.Teacher), edge);
    }

    // ── Case 3 (D20-T7, DEC-042): a student never gets a student row ──

    [Fact]
    public void AStudentNeverGetsAStudentRow_WhateverTheEvidence()
    {
        var (host, teacher, student) = (APerson(), APerson(), APerson());
        var peerHostMarked = APerson();
        var peerCorroborated = APerson();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.RecordStudentPresent(peerHostMarked, host, CommitKind.Booked);
        occurrence.ExpectPart(ActRole.Student, peerCorroborated);
        occurrence.ConfirmOwnPresence(peerCorroborated, ClassEnd);
        occurrence.HostResolvePresence(peerCorroborated, PartFulfilment.Present, host, ClassEnd);

        var edges = occurrence.PendingReflectionEdgesFor(student, During);

        Assert.DoesNotContain(edges, e => e.EdgeKind == ActRole.Student);
        Assert.Equal(2, edges.Count);
    }

    [Fact]
    public void ATeacherOrHost_DoesGetTheStudentRows_SoTheStudentRuleIsAGateAndNotAnAbsence()
    {
        var (host, teacher, student) = (APerson(), APerson(), APerson());
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);

        Assert.Contains(new ReflectionEdge(student, ActRole.Student), occurrence.PendingReflectionEdgesFor(teacher, During));
        Assert.Contains(new ReflectionEdge(student, ActRole.Student), occurrence.PendingReflectionEdgesFor(host, During));
    }

    // ── Case 4 (D20-T7, DEC-057): a tenant-surrogate addressee is never offered ──

    [Fact]
    public void ATenantSurrogateStudent_IsNeverOfferedToTheTeacherOrTheHost()
    {
        var (host, teacher, student) = (APerson(), APerson(), APerson());
        var surrogate = ASurrogate();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.RecordStudentPresent(surrogate, host, CommitKind.Booked);

        var forTeacher = occurrence.PendingReflectionEdgesFor(teacher, During);
        var forHost = occurrence.PendingReflectionEdgesFor(host, During);

        Assert.DoesNotContain(forTeacher, e => e.Subject == surrogate);
        Assert.DoesNotContain(forHost, e => e.Subject == surrogate);
        // The platform-rooted student beside them is still offered: the surrogate rule is a filter, not a blackout.
        Assert.Contains(new ReflectionEdge(student, ActRole.Student), forTeacher);
        Assert.Contains(new ReflectionEdge(student, ActRole.Student), forHost);
    }
}
