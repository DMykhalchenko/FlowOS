using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #8656 — a visit that was not drawn when a class sealed is told to the studio. The message is built from the REAL event, so the
// payload shape the handler reads is the one the outbox writes.
public sealed class VisitDrawFailedHostAlertHandlerTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 27, 9, 0, 0, TimeSpan.Zero);

    private sealed record Built(
        VisitDrawFailedHostAlertHandler Handler,
        List<(NotificationChannel Channel, string RecipientRef, string TemplateKey, string CorrelationKey)> Attempted);

    private static Built Build(PlatformActorId? hostFallback, bool duplicate = false)
    {
        var attempted = new List<(NotificationChannel, string, string, string)>();

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ScheduleSlot?>(null));
        var instructors = Substitute.For<IStudioInstructorRepository>();
        var hostResolver = Substitute.For<ITenantHostResolver>();
        hostResolver.ResolveHostActorAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(hostFallback));

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(duplicate);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var request = ci.ArgAt<NotificationRequest>(0);
                attempted.Add((request.Channel, request.RecipientRef, request.TemplateKey, request.CorrelationKey));
                return Task.FromResult(true);
            });

        var request = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var handler = new VisitDrawFailedHostAlertHandler(
            new BookingHostRecipientResolver(slots, instructors, hostResolver),
            request,
            NullLogger<VisitDrawFailedHostAlertHandler>.Instance);

        return new Built(handler, attempted);
    }

    private static OutboxMessage AMessage(TenantId tenantId, Guid attendanceId) =>
        OutboxMessage.For(
            tenantId,
            typeof(VisitDrawFailed).FullName!,
            JsonSerializer.Serialize(new VisitDrawFailed(
                ActOccurrenceId.New(), SlotId.New(), tenantId, attendanceId, Guid.NewGuid(), "membership.expired", At)),
            At);

    [Fact]
    public async Task HandleAsync_TellsTheHostByEmail_KeyedOnTheAttendance()
    {
        var host = new PlatformActorId(Guid.NewGuid());
        var attendanceId = Guid.NewGuid();
        var built = Build(host);

        await built.Handler.HandleAsync(AMessage(TenantId.New(), attendanceId), CancellationToken.None);

        var attempt = Assert.Single(built.Attempted);
        Assert.Equal(NotificationChannel.Email, attempt.Channel);
        Assert.Equal($"actor:{host.Value}", attempt.RecipientRef);
        Assert.Equal(VisitDrawFailedHostAlertHandler.TemplateKey, attempt.TemplateKey);
        Assert.Equal(attendanceId.ToString(), attempt.CorrelationKey);
    }

    [Fact]
    public async Task HandleAsync_StudioWithNoNotifiableHost_SendsNothing_AndDoesNotThrow()
    {
        var built = Build(hostFallback: null);

        await built.Handler.HandleAsync(AMessage(TenantId.New(), Guid.NewGuid()), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // At-least-once delivery: the redelivered event collides with the row the first attempt wrote and ends quietly.
    [Fact]
    public async Task HandleAsync_ARedeliveredEvent_IsNotSentTwice_AndDoesNotThrow()
    {
        var built = Build(new PlatformActorId(Guid.NewGuid()), duplicate: true);

        await built.Handler.HandleAsync(AMessage(TenantId.New(), Guid.NewGuid()), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }
}
