// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Component;

// #7675 — the student's booking note goes with the student. Payloads come from the same serializer call the
// outbox interceptor uses, so a shape drift in the erasing event fails here and not in production.
public sealed class BookingStudentNoteErasureHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();

    private static (ServiceProvider Provider, IBookingRepository Bookings) Services()
    {
        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetByClientAsync(Arg.Any<TenantId>(), Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.ClientId>(),
                Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>([]));
        bookings.FindByActorSubjectAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>([]));
        var services = new ServiceCollection();
        services.AddSingleton(bookings);
        services.AddScoped<EraseStudentNotesHandler>();
        return (services.BuildServiceProvider(), bookings);
    }

    [Fact]
    public void TheHandlers_SubscribeToTheRealEventTypeNames()
    {
        var (provider, _) = Services();
        using var _ = provider;
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();

        Assert.Equal(typeof(ClientDataErased).FullName, new BookingStudentNoteClientErasureHandler(scopes).EventType);
        Assert.Equal(typeof(PrivacyRequestCompleted).FullName, new BookingStudentNoteAccountErasureHandler(scopes).EventType);
    }

    [Fact]
    public async Task AClientErasure_ClearsThatClientsNotes()
    {
        var (provider, bookings) = Services();
        using var _ = provider;
        var clientId = ClientId();
        var evt = new ClientDataErased(Studio, new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(clientId), DateTimeOffset.UtcNow);
        var message = OutboxMessage.For(Studio, evt.GetType().FullName!, JsonSerializer.Serialize(evt, evt.GetType()), DateTimeOffset.UtcNow);

        await new BookingStudentNoteClientErasureHandler(provider.GetRequiredService<IServiceScopeFactory>())
            .HandleAsync(message, CancellationToken.None);

        await bookings.Received(1).GetByClientAsync(
            Studio, Arg.Is<FlowOS.Modules.Booking.Domain.ValueObjects.ClientId>(c => c.Value == clientId),
            0, int.MaxValue, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnUnreadableClientErasure_Throws_InsteadOfSkippingARealErasure()
    {
        var (provider, _) = Services();
        using var _ = provider;
        var unreadable = OutboxMessage.For(Studio, typeof(ClientDataErased).FullName!, "{}", DateTimeOffset.UtcNow);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new BookingStudentNoteClientErasureHandler(provider.GetRequiredService<IServiceScopeFactory>())
                .HandleAsync(unreadable, CancellationToken.None));

        Assert.Equal("outbox.client_data_erased_unreadable", ex.Message);
    }

    [Fact]
    public async Task ADataExportCompletion_ErasesNothing_AnAccountDeletionClearsTheActorsNotes()
    {
        var (provider, bookings) = Services();
        using var _ = provider;
        var actor = PlatformActorId.New();
        var handler = new BookingStudentNoteAccountErasureHandler(provider.GetRequiredService<IServiceScopeFactory>());
        OutboxMessage Completed(PrivacyRequestType type) => OutboxMessage.For(
            null, typeof(PrivacyRequestCompleted).FullName!,
            JsonSerializer.Serialize(new { ActorId = new { Value = actor.Value }, RequestType = type }), DateTimeOffset.UtcNow);

        await handler.HandleAsync(Completed(PrivacyRequestType.DataExport), CancellationToken.None);
        await bookings.DidNotReceive().FindByActorSubjectAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>());

        await handler.HandleAsync(Completed(PrivacyRequestType.AccountDeletion), CancellationToken.None);
        await bookings.Received(1).FindByActorSubjectAsync(actor, Arg.Any<CancellationToken>());
    }

    private static Guid ClientId() => Guid.NewGuid();
}
