// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #8660 (AUD-ATT-004, INV-ACT-009) — the host's ruling of absence is the host's word: neither an online join
// nor the participant's own confirmation overwrites it before the seal, just as SelfAttestAfterSeal refuses it after.
public sealed class ActOccurrenceHostArbiterTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static (ActOccurrence Occurrence, TrustSubjectRef Student, TrustSubjectRef Host) AClassWhereTheHostRuledAbsent()
    {
        var host = ASubject();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, Now.AddHours(1));
        var student = ASubject();
        occurrence.ExpectPart(ActRole.Student, student);
        occurrence.HostResolvePresence(student, PartFulfilment.NotFulfilled, host, Now);
        return (occurrence, student, host);
    }

    [Fact]
    public void Control_OnlineJoin_DoesNotOverrideTheHostsRulingOfAbsence()
    {
        var (occurrence, student, _) = AClassWhereTheHostRuledAbsent();

        var accepted = occurrence.TrySelfAttestFromOnlineJoin(student, Now);

        Assert.False(accepted);
        Assert.Equal(PartFulfilment.NotFulfilled, Assert.Single(occurrence.Parts, p => p.Subject == student).Fulfilment);
    }

    [Fact]
    public void ConfirmOwnPresence_AfterTheHostRuledAbsent_DoesNotOverwriteTheHostsWord()
    {
        var (occurrence, student, host) = AClassWhereTheHostRuledAbsent();

        var refusal = Assert.Throws<InvalidOperationException>(() => occurrence.ConfirmOwnPresence(student, Now.AddMinutes(5)));

        Assert.Equal("act.non_fulfilment_not_self_correctable", refusal.Message);
        var part = Assert.Single(occurrence.Parts, p => p.Subject == student);
        Assert.Equal(PartFulfilment.NotFulfilled, part.Fulfilment);
        Assert.Equal(NonFulfilmentSource.Host, part.NonFulfilmentSource);
        Assert.Equal(host, part.RecordedBy);
        Assert.Null(part.SelfAttestedAt);
    }
}
