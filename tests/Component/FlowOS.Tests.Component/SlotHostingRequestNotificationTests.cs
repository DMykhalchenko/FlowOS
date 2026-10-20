// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-249 D21-K1 (#7422) — the teacher is told the outcome of a hosting request they sent a studio (DoD#2). In-app,
// to the teacher as an actor, deduped on the request id. These pin the channel/recipient/correlation and the two
// cases that must stay quiet: a redelivered message and a teacher who has muted the channel.
public sealed class SlotHostingRequestNotificationTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Teacher = new(Guid.NewGuid());
    private static readonly SlotHostingRequestId RequestId = SlotHostingRequestId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static OutboxMessage Message<TEvent>(TEvent domainEvent) =>
        OutboxMessage.For(Studio, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now);

    [Fact]
    public async Task Confirmed_WritesOneInAppNote_ToTheTeacher_ScopedToTheStudio()
    {
        var h = Build();

        await new SlotHostingRequestConfirmedNotificationHandler(h.Request, NullLogger<SlotHostingRequestConfirmedNotificationHandler>.Instance)
            .HandleAsync(Message(new SlotHostingRequestConfirmed(RequestId, Studio, Teacher, ScheduleSlotId.New(), Now)), CancellationToken.None);

        var row = Assert.Single(h.Written);
        Assert.Equal(NotificationChannel.InApp, row.Channel);
        Assert.Equal($"actor:{Teacher.Value}", row.RecipientRef);
        Assert.Equal(Studio, row.TenantId);
        Assert.Equal(RequestId.Value.ToString(), row.CorrelationKey);
        Assert.Equal(SlotHostingNotificationTemplateKeys.Confirmed, row.TemplateKey);
    }

    [Fact]
    public async Task Declined_WritesTheDeclinedNote()
    {
        var h = Build();

        await new SlotHostingRequestDeclinedNotificationHandler(h.Request, NullLogger<SlotHostingRequestDeclinedNotificationHandler>.Instance)
            .HandleAsync(Message(new SlotHostingRequestDeclined(RequestId, Studio, Teacher, "full", Now)), CancellationToken.None);

        Assert.Equal(SlotHostingNotificationTemplateKeys.Declined, Assert.Single(h.Written).TemplateKey);
    }

    [Fact]
    public async Task Expired_WritesTheExpiredNote()
    {
        var h = Build();

        await new SlotHostingRequestExpiredNotificationHandler(h.Request, NullLogger<SlotHostingRequestExpiredNotificationHandler>.Instance)
            .HandleAsync(Message(new SlotHostingRequestExpired(RequestId, Studio, Teacher, Now)), CancellationToken.None);

        Assert.Equal(SlotHostingNotificationTemplateKeys.Expired, Assert.Single(h.Written).TemplateKey);
    }

    [Fact]
    public async Task ARedeliveredConfirmed_WritesNothingNew()
    {
        var h = Build();
        var message = Message(new SlotHostingRequestConfirmed(RequestId, Studio, Teacher, ScheduleSlotId.New(), Now));
        var handler = new SlotHostingRequestConfirmedNotificationHandler(h.Request, NullLogger<SlotHostingRequestConfirmedNotificationHandler>.Instance);

        await handler.HandleAsync(message, CancellationToken.None);
        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Single(h.Written);
    }

    [Fact]
    public async Task ATeacherWithTheInAppChannelOff_WritesNothing_AndDoesNotThrow()
    {
        var h = Build(inAppEnabled: false);

        await new SlotHostingRequestConfirmedNotificationHandler(h.Request, NullLogger<SlotHostingRequestConfirmedNotificationHandler>.Instance)
            .HandleAsync(Message(new SlotHostingRequestConfirmed(RequestId, Studio, Teacher, ScheduleSlotId.New(), Now)), CancellationToken.None);

        Assert.Empty(h.Written);
    }

    [Fact]
    public void Handlers_SubscribeToTheirEvents()
    {
        var h = Build();
        Assert.Equal(typeof(SlotHostingRequestConfirmed).FullName,
            new SlotHostingRequestConfirmedNotificationHandler(h.Request, NullLogger<SlotHostingRequestConfirmedNotificationHandler>.Instance).EventType);
        Assert.Equal(typeof(SlotHostingRequestDeclined).FullName,
            new SlotHostingRequestDeclinedNotificationHandler(h.Request, NullLogger<SlotHostingRequestDeclinedNotificationHandler>.Instance).EventType);
        Assert.Equal(typeof(SlotHostingRequestExpired).FullName,
            new SlotHostingRequestExpiredNotificationHandler(h.Request, NullLogger<SlotHostingRequestExpiredNotificationHandler>.Instance).EventType);
    }

    [Fact]
    public void Taxonomy_ClassifiesTheOutcomesAsOperational_SoTheTeacherCanMuteThem()
    {
        Assert.True(NotificationTaxonomy.Classify(SlotHostingNotificationTemplateKeys.Confirmed).IsOptOutable);
        Assert.True(NotificationTaxonomy.Classify(SlotHostingNotificationTemplateKeys.Declined).IsOptOutable);
        Assert.True(NotificationTaxonomy.Classify(SlotHostingNotificationTemplateKeys.Expired).IsOptOutable);
    }

    private sealed class Harness
    {
        public required RequestNotificationHandler Request { get; init; }
        public required List<NotificationRequest> Written { get; init; }
    }

    private static Harness Build(bool inAppEnabled = true)
    {
        var written = new List<NotificationRequest>();

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ci => written.Any(w => w.RecipientRef == ci.ArgAt<string>(1) && w.CorrelationKey == ci.ArgAt<string>(2)
                && w.Channel == ci.ArgAt<NotificationChannel>(3) && w.TemplateKey == ci.ArgAt<string>(4)));
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                written.Add(ci.ArgAt<NotificationRequest>(0));
                return Task.FromResult(true);
            });

        var platformPreferences = Substitute.For<IPlatformNotificationPreferenceRepository>();
        if (!inAppEnabled)
            platformPreferences.FindAsync(Teacher, Arg.Any<string>(), NotificationChannel.InApp, Arg.Any<CancellationToken>())
                .Returns(ci => PlatformNotificationPreference.Create(
                    Teacher, ci.ArgAt<string>(1), NotificationChannel.InApp, isEnabled: false, isMandatory: false));

        var request = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            platformPreferences,
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return new Harness { Request = request, Written = written };
    }
}
