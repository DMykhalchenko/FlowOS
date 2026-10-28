// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Mastery;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-384 / #7345 — the two consumers of OccurrenceSealed for a class of several parts, fed the payload exactly as the outbox stores it. The owner's rulings of 2026-10-28:
// mastery is credited once per distinct practice of the parts; the trust edge is born of presence (only whoever actually led and was marked present), and the
// edges are not multiplied by the parts.
public sealed class ClassPartsSealedConsumersTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 18, 0, 0, TimeSpan.Zero);
    private static readonly TrustSubjectRef Host = TrustSubjectRef.From(PlatformActorId.New());
    private static readonly PlatformActorId TeacherId = PlatformActorId.New();
    private static readonly PlatformActorId StudentId = PlatformActorId.New();

    private readonly IActOccurrenceRepository _occurrences = Substitute.For<IActOccurrenceRepository>();
    private readonly IDisciplineMasteryRepository _mastery = Substitute.For<IDisciplineMasteryRepository>();
    private readonly ITeacherClientRepository _acts = Substitute.For<ITeacherClientRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }

    private ActOccurrence Sealed(string discipline, IReadOnlyList<string>? practiced, PlatformActorId? plannedTeacher = null)
    {
        var occurrence = ActOccurrence.Open(null, SlotId.New(), Host, Now.AddHours(-1), discipline, practicedDisciplines: practiced);
        if (plannedTeacher is { } planned)
            occurrence.ExpectPart(ActRole.Teacher, TrustSubjectRef.From(planned));

        occurrence.RecordTeacherPresent(TrustSubjectRef.From(TeacherId), Host);
        occurrence.RecordStudentPresent(TrustSubjectRef.From(StudentId), Host, CommitKind.Booked);
        occurrence.SealOnTimeout(new AlwaysAssembled());
        _occurrences.FindAsync(occurrence.Id, null, Arg.Any<CancellationToken>()).Returns(occurrence);
        return occurrence;
    }

    private IServiceScopeFactory Services()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_occurrences);
        services.AddSingleton<GetActOccurrenceQueryHandler>();
        services.AddSingleton(_mastery);
        services.AddSingleton<RecordDisciplineMasteryIncrementHandler>();
        services.AddSingleton(_acts);
        services.AddSingleton<AppendTeacherClientActHandler>();
        services.AddSingleton(_clients);
        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }

    private static OutboxMessage Message(ActOccurrence occurrence)
    {
        var sealedEvent = occurrence.DomainEvents.OfType<OccurrenceSealed>().Single();
        return OutboxMessage.For(null, typeof(OccurrenceSealed).FullName!, JsonSerializer.Serialize(sealedEvent), Now);
    }

    private Task Mastery(ActOccurrence occurrence)
        => new OccurrenceSealedMasteryHandler(Services(), NullLogger<OccurrenceSealedMasteryHandler>.Instance).HandleAsync(Message(occurrence), CancellationToken.None);

    private Task Acts(ActOccurrence occurrence)
        => new OccurrenceSealedTeacherClientActHandler(Services(), NullLogger<OccurrenceSealedTeacherClientActHandler>.Instance).HandleAsync(Message(occurrence), CancellationToken.None);

    private IEnumerable<string> CreditedFor(PlatformActorId actor)
        => _mastery.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IDisciplineMasteryRepository.AddOccurrenceCreditAsync))
            .Select(c => (MasteryOccurrenceCredit)c.GetArguments()[0]!)
            .Where(c => c.ActorId == actor)
            .Select(c => c.DisciplineKey);

    private IReadOnlyList<TeacherClientAct> RecordedActs()
        => _acts.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(ITeacherClientRepository.AddActAsync))
            .Select(c => (TeacherClientAct)c.GetArguments()[0]!)
            .ToList();

    [Fact]
    public async Task Mastery_ForAClassOfSeveralParts_CreditsEachDistinctPracticeOnce_ToEveryPresentPerson()
    {
        var occurrence = Sealed("Hatha", ["Hatha", "breathwork", "hatha"]);

        await Mastery(occurrence);

        Assert.Equal(["hatha", "breathwork"], CreditedFor(StudentId));
        Assert.Equal(["hatha", "breathwork"], CreditedFor(TeacherId));
    }

    // Two parts of one practice («віньяса 30 + віньяса 30») are one visit of it: the occurrence stored nothing extra, and the credit is the one it always was.
    [Fact]
    public async Task Mastery_ForTwoPartsOfOnePractice_IsOneCredit()
    {
        var occurrence = Sealed("Vinyasa", ["Vinyasa", "vinyasa"]);

        await Mastery(occurrence);

        Assert.Equal(["vinyasa"], CreditedFor(StudentId));
    }

    [Fact]
    public async Task Mastery_ForAClassOfOnePractice_IsExactlyWhatItWasBefore()
    {
        var occurrence = Sealed("Hatha", null);

        await Mastery(occurrence);

        Assert.Equal(["hatha"], CreditedFor(StudentId));
    }

    // At-least-once delivery: a practice already credited for this occurrence is skipped, a practice not yet credited still counts.
    [Fact]
    public async Task Mastery_OnARedelivery_SkipsThePracticeAlreadyCredited_AndCreditsTheOther()
    {
        var occurrence = Sealed("Hatha", ["Hatha", "breathwork"]);
        _mastery.HasCreditedOccurrenceAsync(StudentId, Arg.Any<MasteryOccurrenceRef>(), "Hatha", Arg.Any<CancellationToken>()).Returns(true);

        await Mastery(occurrence);

        Assert.Equal(["breathwork"], CreditedFor(StudentId));
    }

    // Owner 2026-10-28, item 8: the edge is one per (acting person × student) — the parts do not multiply it, the Host's included.
    [Fact]
    public async Task TheEdges_ForAClassOfSeveralParts_AreNotMultipliedByTheParts()
    {
        _acts.ActExistsAsync(Arg.Any<PlatformActorId>(), Arg.Any<PlatformActorId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);
        var occurrence = Sealed("Hatha", ["Hatha", "breathwork", "meditation"]);

        await Acts(occurrence);

        var acts = RecordedActs();
        Assert.Equal(2, acts.Count);
        Assert.All(acts, a => Assert.Equal(StudentId, a.ClientActorId));
        Assert.Single(acts, a => a.TeacherId == TeacherId);
    }

    // Owner 2026-10-28, item 2: trust is born of presence, not of the schedule. The teacher the schedule planned did not come; the person marked present did.
    [Fact]
    public async Task TheEdge_GoesToWhoActuallyLed_NotToThePlannedLeaderWhoWasAbsent()
    {
        _acts.ActExistsAsync(Arg.Any<PlatformActorId>(), Arg.Any<PlatformActorId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);
        var planned = PlatformActorId.New();
        var occurrence = Sealed("Hatha", ["Hatha", "breathwork"], plannedTeacher: planned);

        await Acts(occurrence);

        var acts = RecordedActs();
        Assert.Contains(acts, a => a.TeacherId == TeacherId);
        Assert.DoesNotContain(acts, a => a.TeacherId == planned);
    }

    [Fact]
    public async Task TheEdge_OfAPlannedLeaderWhoWasNeverMarkedPresent_IsNotRecorded()
    {
        _acts.ActExistsAsync(Arg.Any<PlatformActorId>(), Arg.Any<PlatformActorId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);
        var planned = PlatformActorId.New();
        var occurrence = ActOccurrence.Open(null, SlotId.New(), Host, Now.AddHours(-1), "Hatha", practicedDisciplines: ["Hatha", "breathwork"]);
        occurrence.ExpectPart(ActRole.Teacher, TrustSubjectRef.From(planned));
        occurrence.RecordStudentPresent(TrustSubjectRef.From(StudentId), Host, CommitKind.Booked);
        // Nobody marked the planned leader present: the timeout resolves the still-pending part as not fulfilled before it seals, as the real sweep does.
        occurrence.ResolvePendingPartsAsNotFulfilled();
        occurrence.SealOnTimeout(new AlwaysAssembled());
        _occurrences.FindAsync(occurrence.Id, null, Arg.Any<CancellationToken>()).Returns(occurrence);

        await Acts(occurrence);

        Assert.DoesNotContain(RecordedActs(), a => a.TeacherId == planned);
    }
}
