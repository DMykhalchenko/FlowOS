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
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6796 — SessionInterestAcknowledged had ZERO consumers. These tests pin who is told, on which channel, where the
// card opens, and the two cases that must stay quiet rather than loud: a redelivered message and a student who
// has muted the channel.
public sealed class SessionInterestAcknowledgedNotificationTests
{
    private static readonly PlatformActorId Student = new(Guid.NewGuid());
    private static readonly PlatformActorId Practitioner = new(Guid.NewGuid());

    [Fact]
    public async Task Handler_WritesOneInAppNotification_ToTheStudent_UnderThePlatformTenant()
    {
        var h = Build();
        var request = AnAcknowledgedRequest();

        await h.Handler.HandleAsync(AMessage(request), CancellationToken.None);

        var row = Assert.Single(h.Written);
        Assert.Equal(NotificationChannel.InApp, row.Channel);
        Assert.Equal($"actor:{Student.Value}", row.RecipientRef);
        Assert.Equal(TenantId.Platform, row.TenantId);
        Assert.Equal(request.Id.Value.ToString(), row.CorrelationKey);
        Assert.Equal(SessionInterestAcknowledgedNotificationHandler.TemplateKey, row.TemplateKey);
    }

    [Fact]
    public async Task Handler_NamesThePractitioner_AndLinksToTheStudentsInterestList()
    {
        var h = Build();

        await h.Handler.HandleAsync(AMessage(AnAcknowledgedRequest()), CancellationToken.None);

        var p = Assert.Single(h.Written).Parameters;
        Assert.Equal("Ірина Коваль", p["Name"]);
        var route = p[NotificationParameterKeys.TargetRoute];
        Assert.Equal($"/me/feed?group={FeedGroupPolicy.FavoritesId}&view={FeedGroupPolicy.ViewInterest}", route);
        Assert.Equal(route, NotificationTarget.Resolve(SessionInterestAcknowledgedNotificationHandler.TemplateKey, route));
    }

    [Fact]
    public async Task Handler_APractitionerWithNoProfile_OmitsTheName_RatherThanSendingABlankOne()
    {
        var h = Build(practitionerName: null);

        await h.Handler.HandleAsync(AMessage(AnAcknowledgedRequest()), CancellationToken.None);

        var p = Assert.Single(h.Written).Parameters;
        Assert.DoesNotContain("Name", p.Keys);
        Assert.Contains(NotificationParameterKeys.TargetRoute, p.Keys);
    }

    // A student who switched the in-app channel off for this type is refused by the domain; that is a permanent
    // answer, so it is logged and dropped — not thrown, which would make the drain retry it forever.
    [Fact]
    public async Task Handler_AStudentWithTheInAppChannelOff_WritesNothing_AndDoesNotThrow()
    {
        var h = Build(inAppEnabled: false);

        await h.Handler.HandleAsync(AMessage(AnAcknowledgedRequest()), CancellationToken.None);

        Assert.Empty(h.Written);
    }

    [Fact]
    public async Task Handler_ARedeliveredMessage_WritesNothingNew()
    {
        var h = Build();
        var message = AMessage(AnAcknowledgedRequest());

        await h.Handler.HandleAsync(message, CancellationToken.None);
        await h.Handler.HandleAsync(message, CancellationToken.None);

        Assert.Single(h.Written);
    }

    [Fact]
    public void Handler_SubscribesToSessionInterestAcknowledged() =>
        Assert.Equal(typeof(SessionInterestAcknowledged).FullName, Build().Handler.EventType);

    [Fact]
    public void Taxonomy_ClassifiesTheTypeAsOperationalSoTheStudentCanMuteIt() =>
        Assert.True(NotificationTaxonomy.Classify(SessionInterestAcknowledgedNotificationHandler.TemplateKey).IsOptOutable);

    private static SessionInterestRequest AnAcknowledgedRequest()
    {
        var request = SessionInterestRequest.Request(
            Student, Practitioner, new RequestedWindow(DateTimeOffset.UtcNow.AddDays(2)), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, null, null, DateTimeOffset.UtcNow);
        request.Acknowledge(DateTimeOffset.UtcNow);
        return request;
    }

    private static OutboxMessage AMessage(SessionInterestRequest request) =>
        OutboxMessage.For(
            TenantId.Platform,
            typeof(SessionInterestAcknowledged).FullName!,
            JsonSerializer.Serialize(new SessionInterestAcknowledged(
                request.Id, request.StudentId, request.PractitionerId!.Value, DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    private sealed class Harness
    {
        public required SessionInterestAcknowledgedNotificationHandler Handler { get; init; }
        public required List<NotificationRequest> Written { get; init; }
    }

    private static Harness Build(string? practitionerName = "Ірина Коваль", bool inAppEnabled = true)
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

        var platformPreferences = ExplicitEmailOptIn.PlatformPreferences();
        if (!inAppEnabled)
        {
            platformPreferences.FindAsync(
                Student, SessionInterestAcknowledgedNotificationHandler.TemplateKey, NotificationChannel.InApp, Arg.Any<CancellationToken>())
                .Returns(PlatformNotificationPreference.Create(
                    Student, SessionInterestAcknowledgedNotificationHandler.TemplateKey, NotificationChannel.InApp, isEnabled: false, isMandatory: false));
        }

        var practitioners = Substitute.For<IPractitionerProfileRepository>();
        practitioners.FindByActorAsync(Practitioner, Arg.Any<CancellationToken>())
            .Returns(practitionerName is null ? null : PractitionerProfile.Create(Practitioner, practitionerName));

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            platformPreferences,
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return new Harness
        {
            Handler = new SessionInterestAcknowledgedNotificationHandler(
                practitioners, request, NullLogger<SessionInterestAcknowledgedNotificationHandler>.Instance),
            Written = written,
        };
    }
}
