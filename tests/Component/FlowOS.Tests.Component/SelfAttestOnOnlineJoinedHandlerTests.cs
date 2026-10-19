// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSubject = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

// #7369 (DEC-233) — the Web consumer that turns Booking's OnlineJoined into an Attendance self-attestation. The payload
// is the REAL event serialised the way the outbox interceptor does, so a renamed field breaks here and not in production.
// Under test: which subject shape resolves the expected part (platform actor / linked client / surrogate), that the
// occurrence is looked up by the event's own tenant (and by none for a class with no studio), and that a redelivery or a
// stranger is a quiet no-op — an outbox consumer that throws poisons the message for its co-subscribers.
public sealed class SelfAttestOnOnlineJoinedHandlerTests
{
    private static readonly DateTimeOffset JoinedAt = new(2026, 10, 19, 15, 0, 0, TimeSpan.Zero);

    private sealed record Built(SelfAttestOnOnlineJoinedHandler Handler, IActOccurrenceRepository Occurrences);

    private static Built Build(ActOccurrence? occurrence, Client? client = null)
    {
        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.FindBySlotAsync(Arg.Any<SlotId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(occurrence));

        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<CrmClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(client));

        return new Built(new SelfAttestOnOnlineJoinedHandler(new SelfAttestFromOnlineJoinHandler(occurrences), clients, NullLogger<SelfAttestOnOnlineJoinedHandler>.Instance), occurrences);
    }

    private static OutboxMessage AJoin(TenantId? tenantId, BookingSubject subject, Guid slotId)
    {
        var joined = new OnlineJoined(
            tenantId, BookingId.New(), subject, new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(slotId), JoinedAt);
        return OutboxMessage.For(tenantId, typeof(OnlineJoined).FullName!, JsonSerializer.Serialize(joined, joined.GetType()), JoinedAt);
    }

    private static ActOccurrence OpenWith(TenantId? tenantId, SlotId slotId, TrustSubjectRef expected)
    {
        var occurrence = ActOccurrence.Open(tenantId, slotId, TrustSubjectRef.From(PlatformActorId.New()), JoinedAt.AddHours(1));
        occurrence.ExpectPart(ActRole.Student, expected);
        return occurrence;
    }

    [Fact]
    public async Task HandleAsync_ForAPlatformActorOfAStudioLessClass_SelfAttestsTheirPart_LookedUpWithNoTenant()
    {
        var actor = PlatformActorId.New();
        var slotId = SlotId.New();
        var part = TrustSubjectRef.From(actor);
        var occurrence = OpenWith(null, slotId, part);
        var built = Build(occurrence);

        await built.Handler.HandleAsync(AJoin(null, BookingSubject.OfActor(actor), slotId.Value), CancellationToken.None);

        var attested = occurrence.Parts.Single(p => p.Subject == part);
        Assert.Equal(PresenceEvidence.SelfAttested, attested.Evidence);
        Assert.Equal(JoinedAt, attested.SelfAttestedAt);
        await built.Occurrences.Received(1).FindBySlotAsync(slotId, null, Arg.Any<CancellationToken>());
        await built.Occurrences.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_ForAClientLinkedToAnAccount_ResolvesTheLinkedActorsPart_UnderTheEventsTenant()
    {
        var tenantId = TenantId.New();
        var actor = PlatformActorId.New();
        var client = Client.CreateLinked(tenantId, actor, "ola@example.test", "Олена");
        var slotId = SlotId.New();
        var part = TrustSubjectRef.From(actor);
        var occurrence = OpenWith(tenantId, slotId, part);
        var built = Build(occurrence, client);

        await built.Handler.HandleAsync(AJoin(tenantId, BookingSubject.OfClient(new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(client.Id.Value)), slotId.Value), CancellationToken.None);

        Assert.Equal(PresenceEvidence.SelfAttested, occurrence.Parts.Single(p => p.Subject == part).Evidence);
        await built.Occurrences.Received(1).FindBySlotAsync(slotId, tenantId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_ForAClientWithNoAccount_ResolvesTheTenantSurrogatePart()
    {
        var tenantId = TenantId.New();
        var client = Client.Create(tenantId, "Тарас", "Бондар", email: null, phone: "+380671112233", gdprConsentGiven: true);
        var slotId = SlotId.New();
        var surrogate = TrustSubjectRef.From(tenantId, new ClientId(client.Id.Value));
        var occurrence = OpenWith(tenantId, slotId, surrogate);
        var built = Build(occurrence, client);

        await built.Handler.HandleAsync(AJoin(tenantId, BookingSubject.OfClient(new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(client.Id.Value)), slotId.Value), CancellationToken.None);

        Assert.Equal(PresenceEvidence.SelfAttested, occurrence.Parts.Single(p => p.Subject == surrogate).Evidence);
    }

    [Fact]
    public async Task HandleAsync_Redelivered_WritesOnceAndNeverThrows()
    {
        var actor = PlatformActorId.New();
        var slotId = SlotId.New();
        var part = TrustSubjectRef.From(actor);
        var occurrence = OpenWith(null, slotId, part);
        var built = Build(occurrence);
        var message = AJoin(null, BookingSubject.OfActor(actor), slotId.Value);

        await built.Handler.HandleAsync(message, CancellationToken.None);
        await built.Handler.HandleAsync(message, CancellationToken.None);

        await built.Occurrences.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        Assert.Single(occurrence.DomainEvents.OfType<FlowOS.Modules.Attendance.Domain.Events.ParticipantMarkedPresent>(), e => e.Subject == part);
    }

    [Fact]
    public async Task HandleAsync_ForAParticipantWithNoExpectedPart_SavesNothing()
    {
        var slotId = SlotId.New();
        var occurrence = OpenWith(null, slotId, TrustSubjectRef.From(PlatformActorId.New()));
        var built = Build(occurrence);

        await built.Handler.HandleAsync(AJoin(null, BookingSubject.OfActor(PlatformActorId.New()), slotId.Value), CancellationToken.None);

        await built.Occurrences.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_BeforeTheOccurrenceIsOpened_SavesNothing()
    {
        var built = Build(occurrence: null);

        await built.Handler.HandleAsync(AJoin(null, BookingSubject.OfActor(PlatformActorId.New()), Guid.NewGuid()), CancellationToken.None);

        await built.Occurrences.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // Tenant isolation: the client is looked up in the EVENT'S tenant, so a booking in one studio never resolves a part
    // of another studio's class. The substitute answers null only for a different tenant — the control for the tests above.
    [Fact]
    public async Task HandleAsync_ForAClientOfAnotherTenant_ResolvesNoPart()
    {
        var tenantId = TenantId.New();
        var client = Client.Create(TenantId.New(), "Марія", "Гнатюк", email: null, phone: "+380671112255", gdprConsentGiven: true);
        var slotId = SlotId.New();
        var occurrence = OpenWith(tenantId, slotId, TrustSubjectRef.From(tenantId, new ClientId(client.Id.Value)));
        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.FindBySlotAsync(slotId, tenantId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ActOccurrence?>(occurrence));
        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<CrmClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(call.ArgAt<TenantId>(1) == client.TenantId ? client : null));
        var handler = new SelfAttestOnOnlineJoinedHandler(new SelfAttestFromOnlineJoinHandler(occurrences), clients, NullLogger<SelfAttestOnOnlineJoinedHandler>.Instance);

        await handler.HandleAsync(
            AJoin(tenantId, BookingSubject.OfClient(new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(client.Id.Value)), slotId.Value),
            CancellationToken.None);

        await occurrences.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        Assert.All(occurrence.Parts.Where(p => p.Role == ActRole.Student), p => Assert.Null(p.SelfAttestedAt));
    }

    [Fact]
    public async Task HandleAsync_WithAnUnreadablePayload_Fails()
    {
        var built = Build(occurrence: null);
        var message = OutboxMessage.For(null, typeof(OnlineJoined).FullName!, "null", JoinedAt);

        await Assert.ThrowsAsync<InvalidOperationException>(() => built.Handler.HandleAsync(message, CancellationToken.None));
    }
}
