// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Web.Booking;

// #7675 — the student's note goes with the student. Two signals, because a booking has two subjects:
//
//   * a studio CLIENT — CRM erased the client (ClientDataErased). The note sits on that client's bookings.
//   * a platform ACTOR — a venue-less booking; the account was deleted (PrivacyRequestCompleted, AccountDeletion),
//     the same signal the other module-local erasures read.
//
// Both are idempotent: a redelivery finds nothing still carrying a note. The projection's copy of the text
// is removed by the erasure instruction ClientDataErased already writes (IErasesPersonalData).
public sealed class BookingStudentNoteClientErasureHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public BookingStudentNoteClientErasureHandler(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public string EventType => typeof(ClientDataErased).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ClientDataErasedPayload>(message.Payload);

        // An unreadable erasure must be loud: skipping it would leave a real person's note behind.
        if (payload?.TenantId is null || payload.ClientId is null)
            throw new InvalidOperationException("outbox.client_data_erased_unreadable");

        using var scope = _scopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<EraseStudentNotesHandler>()
            .HandleAsync(
                new EraseClientStudentNotesCommand(
                    new TenantId(payload.TenantId.Value), new ClientId(payload.ClientId.Value)),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record ClientDataErasedPayload(GuidValue? TenantId, GuidValue? ClientId);
}

public sealed class BookingStudentNoteAccountErasureHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public BookingStudentNoteAccountErasureHandler(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public string EventType => typeof(PrivacyRequestCompleted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PrivacyRequestCompletedPayload>(message.Payload);

        // A MISSING RequestType would default to ordinal 0 (DataExport) and silently skip a real deletion.
        if (payload?.ActorId is null || payload.RequestType is null)
            throw new InvalidOperationException("outbox.privacy_request_completed_unreadable");

        if (payload.RequestType.Value != PrivacyRequestType.AccountDeletion)
            return;

        using var scope = _scopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<EraseStudentNotesHandler>()
            .HandleAsync(
                new EraseActorStudentNotesCommand(new PlatformActorId(payload.ActorId.Value)), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
