// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D49-D7a / #9546 — the teacher is told in-app that an operator took one of their own disciplines down, with the reason.
public sealed class OwnDisciplineTakenDownNotificationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 9, 0, 0, TimeSpan.Zero);

    private static (OwnDisciplineTakenDownNotificationHandler Handler, List<NotificationRequest> Attempted) Build()
    {
        var attempted = new List<NotificationRequest>();
        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci => { attempted.Add(ci.ArgAt<NotificationRequest>(0)); return Task.FromResult(true); });

        var request = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return (new OwnDisciplineTakenDownNotificationHandler(request, NullLogger<OwnDisciplineTakenDownNotificationHandler>.Instance), attempted);
    }

    private static OutboxMessage Message(PlatformActorId teacher, string discipline, string reason)
    {
        var e = new OwnDisciplineTakenDown(teacher, PractitionerProfileId.From(Guid.NewGuid()), discipline, reason, Now, PlatformActorId.New());
        return OutboxMessage.For(null, e.GetType().FullName!, JsonSerializer.Serialize(e), Now);
    }

    [Fact]
    public async Task TheTeacher_GetsOneInAppNotice_WithTheDisciplineAndTheReason()
    {
        var teacher = PlatformActorId.New();
        var (handler, attempted) = Build();

        await handler.HandleAsync(Message(teacher, "Акройога для пар", "Назва — реклама з телефоном"), CancellationToken.None);

        var notice = Assert.Single(attempted);
        Assert.Equal(NotificationChannel.InApp, notice.Channel);
        Assert.Equal(OwnDisciplineTakenDownNotificationHandler.TemplateKey, notice.TemplateKey);
        Assert.Equal(RecipientRef.ForActor(teacher.Value).ToString(), notice.RecipientRef);
        Assert.Equal("Акройога для пар", notice.Parameters["Discipline"]);
        Assert.Equal("Назва — реклама з телефоном", notice.Parameters["Reason"]);
    }

    [Fact]
    public async Task AnUnreadablePayload_Throws_SoTheDrainCanRetry()
    {
        var (handler, _) = Build();
        var message = OutboxMessage.For(null, typeof(OwnDisciplineTakenDown).FullName!, "{}", Now);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(message, CancellationToken.None));
    }
}
