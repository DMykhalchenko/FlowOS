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

// DEC-364 / #7393 slice 3 — the two consumers of OccurrenceSealed that read the event's tenant themselves, fed the payload exactly as the outbox stores it
// (the event serialised by System.Text.Json, so "TenantId":null for a class with no studio). A consumer that still assumed a tenant would throw here —
// and an outbox message that throws is retried for ever.
public sealed class StudioLessOccurrenceSealedConsumersTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 18, 0, 0, TimeSpan.Zero);
    private static readonly TrustSubjectRef Host = TrustSubjectRef.From(PlatformActorId.New());
    private static readonly PlatformActorId TeacherId = PlatformActorId.New();
    private static readonly PlatformActorId StudentId = PlatformActorId.New();

    private readonly IActOccurrenceRepository _occurrences = Substitute.For<IActOccurrenceRepository>();
    private readonly IDisciplineMasteryRepository _mastery = Substitute.For<IDisciplineMasteryRepository>();
    private readonly ITeacherClientRepository _acts = Substitute.For<ITeacherClientRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();

    private ActOccurrence SealedWithNoStudio()
    {
        var occurrence = ActOccurrence.Open(null, SlotId.New(), Host, Now.AddHours(-1), "Hatha");
        occurrence.RecordTeacherPresent(TrustSubjectRef.From(TeacherId), Host);
        occurrence.RecordStudentPresent(TrustSubjectRef.From(StudentId), Host, CommitKind.Booked);
        occurrence.SealOnTimeout(new AlwaysAssembled());
        // The repository answers ONLY for the studio-less lookup: a call with any tenant gets nothing, as the real one would.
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
        Assert.Null(sealedEvent.TenantId);
        return OutboxMessage.For(null, typeof(OccurrenceSealed).FullName!, JsonSerializer.Serialize(sealedEvent), Now);
    }

    [Fact]
    public async Task Mastery_IsCreditedForAClassWithNoStudio_ToEveryPresentPerson()
    {
        var occurrence = SealedWithNoStudio();
        _mastery.HasCreditedOccurrenceAsync(Arg.Any<PlatformActorId>(), Arg.Any<MasteryOccurrenceRef>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);

        await new OccurrenceSealedMasteryHandler(Services(), NullLogger<OccurrenceSealedMasteryHandler>.Instance)
            .HandleAsync(Message(occurrence), CancellationToken.None);

        // Looked up as the occurrence of NO studio — never as "any tenant".
        await _occurrences.Received(1).FindAsync(occurrence.Id, null, Arg.Any<CancellationToken>());
        await _mastery.Received().AddOccurrenceCreditAsync(Arg.Is<MasteryOccurrenceCredit>(c => c.ActorId == StudentId), Arg.Any<CancellationToken>());
        await _mastery.Received().AddOccurrenceCreditAsync(Arg.Is<MasteryOccurrenceCredit>(c => c.ActorId == TeacherId), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheTeacherClientAct_IsRecordedForAClassWithNoStudio_WithoutLookingInAnyStudiosCrm()
    {
        var occurrence = SealedWithNoStudio();
        _acts.ActExistsAsync(Arg.Any<PlatformActorId>(), Arg.Any<PlatformActorId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);

        await new OccurrenceSealedTeacherClientActHandler(Services(), NullLogger<OccurrenceSealedTeacherClientActHandler>.Instance)
            .HandleAsync(Message(occurrence), CancellationToken.None);

        // The act is platform-scoped: it names two people. Only the best-effort label comes from a tenant CRM, and there is none to ask (INV-REL-002).
        await _acts.Received().AddActAsync(Arg.Is<TeacherClientAct>(a => a.ClientActorId == StudentId), Arg.Any<CancellationToken>());
        await _clients.DidNotReceiveWithAnyArgs().FindByLinkedActorAsync(default, default, default);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
