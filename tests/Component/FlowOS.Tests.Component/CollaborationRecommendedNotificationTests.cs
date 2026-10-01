using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6777 — CollaborationRecommended had ZERO consumers. These tests pin who is told in each direction and under which
// tenant, what the message carries, and the rules that keep the Email fallback from reaching someone it should not:
// a card they read, a recommendation that is no longer Open, or a second check of the same recommendation.
public sealed class CollaborationRecommendedNotificationTests
{
    private static readonly PlatformActorId Recommender = new(Guid.NewGuid());
    private static readonly PlatformActorId Practitioner = new(Guid.NewGuid());
    private static readonly PlatformActorId HostOne = new(Guid.NewGuid());
    private static readonly PlatformActorId HostTwo = new(Guid.NewGuid());
    private static readonly TenantId Studio = TenantId.New();
    private static readonly TenantId OtherStudio = TenantId.New();

    [Fact]
    public async Task StudioToPractitioner_WritesOneInAppNotification_ToThePractitioner_UnderThePlatformTenant()
    {
        var h = Build();
        var recommendation = ARecommendation(RecommendationDirection.StudioToPractitioner);

        await h.Handler.HandleAsync(AMessage(recommendation), CancellationToken.None);

        var row = Assert.Single(h.Written);
        Assert.Equal(NotificationChannel.InApp, row.Channel);
        Assert.Equal($"actor:{Practitioner.Value}", row.RecipientRef);
        Assert.Equal(TenantId.Platform, row.TenantId);
        Assert.Equal(recommendation.Id.Value.ToString(), row.CorrelationKey);
        Assert.Equal(CollaborationRecommendedNotificationHandler.TemplateKey, row.TemplateKey);
    }

    [Fact]
    public async Task PractitionerToStudio_WritesOneInAppNotification_PerHost_UnderTheStudiosOwnTenant()
    {
        var h = Build(hosts: [HostOne, HostTwo]);

        await h.Handler.HandleAsync(AMessage(ARecommendation(RecommendationDirection.PractitionerToStudio)), CancellationToken.None);

        Assert.Equal(2, h.Written.Count);
        Assert.All(h.Written, r =>
        {
            Assert.Equal(Studio, r.TenantId);
            Assert.Equal(NotificationChannel.InApp, r.Channel);
        });
        Assert.Equivalent(new[] { $"actor:{HostOne.Value}", $"actor:{HostTwo.Value}" }, h.Written.Select(r => r.RecipientRef));
    }

    // Tenant isolation: a studio's hosts are listed from THAT studio only, so another studio is never addressed.
    [Fact]
    public async Task PractitionerToStudio_NeverAddressesAnotherStudiosHost()
    {
        var h = Build(hosts: [HostOne]);
        h.OtherStudioHosts.Add(HostTwo);

        await h.Handler.HandleAsync(AMessage(ARecommendation(RecommendationDirection.PractitionerToStudio)), CancellationToken.None);

        var row = Assert.Single(h.Written);
        Assert.Equal($"actor:{HostOne.Value}", row.RecipientRef);
    }

    [Fact]
    public async Task PractitionerToStudio_AStudioWithNoHost_WritesNothing_AndDoesNotThrow()
    {
        var h = Build(hosts: []);

        await h.Handler.HandleAsync(AMessage(ARecommendation(RecommendationDirection.PractitionerToStudio)), CancellationToken.None);

        Assert.Empty(h.Written);
    }

    [Fact]
    public async Task StudioToPractitioner_NamesTheRecommender_TheStudio_AndTheNote_AndLinksToTheCollaborations()
    {
        var h = Build();

        var recommendation = ARecommendation(RecommendationDirection.StudioToPractitioner, "Great fit");

        await h.Handler.HandleAsync(AMessage(recommendation), CancellationToken.None);

        var p = Assert.Single(h.Written).Parameters;
        Assert.Equal("Anna", p["Name"]);
        Assert.Equal("Синтез", p["Subject"]);
        Assert.Equal("Great fit", p["Note"]);
        Assert.Equal($"/practitioner/find-space?recommendation={recommendation.Id.Value}", p[NotificationParameterKeys.TargetRoute]);
        Assert.Equal(p[NotificationParameterKeys.TargetRoute], NotificationTarget.Resolve(CollaborationRecommendedNotificationHandler.TemplateKey, p[NotificationParameterKeys.TargetRoute]));
    }

    [Fact]
    public async Task PractitionerToStudio_NamesThePractitioner_AndLinksToTheirSheetInThePractitionersCell()
    {
        var h = Build(hosts: [HostOne]);
        var recommendation = ARecommendation(RecommendationDirection.PractitionerToStudio);

        await h.Handler.HandleAsync(AMessage(recommendation), CancellationToken.None);

        var p = Assert.Single(h.Written).Parameters;
        Assert.Equal("Anna", p["Name"]);
        Assert.Equal("Ірина Коваль", p["Subject"]);
        Assert.Equal(
            $"/me/feed?group=practitioners&item={Practitioner.Value}&recommendation={recommendation.Id.Value}",
            p[NotificationParameterKeys.TargetRoute]);
    }

    [Fact]
    public async Task ARecommenderWithNoProfile_OmitsTheName_RatherThanSendingABlankOne()
    {
        var h = Build(recommenderName: null);

        await h.Handler.HandleAsync(AMessage(ARecommendation(RecommendationDirection.StudioToPractitioner)), CancellationToken.None);

        var p = Assert.Single(h.Written).Parameters;
        Assert.DoesNotContain("Name", p.Keys);
        Assert.DoesNotContain("Note", p.Keys);
        Assert.Contains("Subject", p.Keys);
    }

    [Fact]
    public async Task ARedeliveredMessage_WritesNothingNew()
    {
        var h = Build(hosts: [HostOne, HostTwo]);
        var message = AMessage(ARecommendation(RecommendationDirection.PractitionerToStudio));

        await h.Handler.HandleAsync(message, CancellationToken.None);
        await h.Handler.HandleAsync(message, CancellationToken.None);

        Assert.Equal(2, h.Written.Count);
    }

    [Fact]
    public void Handler_SubscribesToCollaborationRecommended() =>
        Assert.Equal(typeof(CollaborationRecommended).FullName, Build().Handler.EventType);

    [Theory]
    [InlineData(RecommendationDirection.StudioToPractitioner)]
    [InlineData(RecommendationDirection.PractitionerToStudio)]
    public async Task Fallback_AnUnreadNotificationOnAnOpenRecommendation_GetsExactlyOneEmail_EvenWhenChecked_Again(RecommendationDirection direction)
    {
        var h = Build(hosts: [HostOne]);
        var recommendation = ARecommendation(direction);
        var inApp = await h.InAppAsync(recommendation);

        var first = await h.Sweeper.SweepAsync(inApp.RequestedAtUtc + CollaborationRecommendationEmailFallbackSweeper.Delay, CancellationToken.None);
        var second = await h.Sweeper.SweepAsync(inApp.RequestedAtUtc + CollaborationRecommendationEmailFallbackSweeper.Delay + TimeSpan.FromMinutes(15), CancellationToken.None);

        Assert.Equal(1, first);
        Assert.Equal(0, second);
        var email = Assert.Single(h.Written, r => r.Channel == NotificationChannel.Email);
        Assert.Equal(inApp.RecipientRef, email.RecipientRef);
        Assert.Equal(inApp.TenantId, email.TenantId);
        Assert.Equal(inApp.CorrelationKey, email.CorrelationKey);
        Assert.Equal(inApp.Parameters[NotificationParameterKeys.TargetRoute], email.Parameters[NotificationParameterKeys.TargetRoute]);
    }

    [Fact]
    public async Task Fallback_BeforeTheDelay_SendsNothing()
    {
        var h = Build();
        var inApp = await h.InAppAsync(ARecommendation(RecommendationDirection.StudioToPractitioner));

        await h.Sweeper.SweepAsync(inApp.RequestedAtUtc + CollaborationRecommendationEmailFallbackSweeper.Delay - TimeSpan.FromMinutes(1), CancellationToken.None);

        Assert.DoesNotContain(h.Written, r => r.Channel == NotificationChannel.Email);
    }

    [Fact]
    public async Task Fallback_ANotificationTheyRead_GetsNoEmail()
    {
        var h = Build();
        var inApp = await h.InAppAsync(ARecommendation(RecommendationDirection.StudioToPractitioner));
        inApp.MarkRead(DateTimeOffset.UtcNow);

        await h.Sweeper.SweepAsync(inApp.RequestedAtUtc + CollaborationRecommendationEmailFallbackSweeper.Delay, CancellationToken.None);

        Assert.DoesNotContain(h.Written, r => r.Channel == NotificationChannel.Email);
    }

    // One host reading the card does not silence the other: each recipient has their own row and their own fallback.
    [Fact]
    public async Task Fallback_OnlyTheHostWhoDidNotRead_GetsTheEmail()
    {
        var h = Build(hosts: [HostOne, HostTwo]);
        var recommendation = ARecommendation(RecommendationDirection.PractitionerToStudio);
        await h.InAppAsync(recommendation);
        var read = h.Written.Single(r => r.RecipientRef == $"actor:{HostOne.Value}");
        read.MarkRead(DateTimeOffset.UtcNow);

        await h.Sweeper.SweepAsync(read.RequestedAtUtc + CollaborationRecommendationEmailFallbackSweeper.Delay, CancellationToken.None);

        var email = Assert.Single(h.Written, r => r.Channel == NotificationChannel.Email);
        Assert.Equal($"actor:{HostTwo.Value}", email.RecipientRef);
    }

    [Theory]
    [InlineData("dismiss")]
    [InlineData("supersede")]
    public async Task Fallback_ARecommendationThatIsNoLongerOpen_GetsNoEmail(string resolution)
    {
        var h = Build();
        var recommendation = ARecommendation(RecommendationDirection.StudioToPractitioner);
        var inApp = await h.InAppAsync(recommendation);
        if (resolution == "dismiss")
            recommendation.Dismiss(DateTimeOffset.UtcNow);
        else
            recommendation.Supersede(DateTimeOffset.UtcNow);

        await h.Sweeper.SweepAsync(inApp.RequestedAtUtc + CollaborationRecommendationEmailFallbackSweeper.Delay, CancellationToken.None);

        Assert.DoesNotContain(h.Written, r => r.Channel == NotificationChannel.Email);
    }

    private static CollaborationRecommendation ARecommendation(RecommendationDirection direction, string? note = null) =>
        CollaborationRecommendation.Recommend(Recommender, direction, Practitioner, Studio, note, DateTimeOffset.UtcNow);

    private static OutboxMessage AMessage(CollaborationRecommendation recommendation) =>
        OutboxMessage.For(
            TenantId.Platform,
            typeof(CollaborationRecommended).FullName!,
            JsonSerializer.Serialize(new CollaborationRecommended(
                recommendation.Id, recommendation.RecommenderId, recommendation.Direction, recommendation.PractitionerId,
                recommendation.StudioId, recommendation.Note, DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    private sealed class Harness
    {
        public required CollaborationRecommendedNotificationHandler Handler { get; init; }
        public required CollaborationRecommendationEmailFallbackSweeper Sweeper { get; init; }
        public required List<NotificationRequest> Written { get; init; }
        public required Dictionary<CollaborationRecommendationId, CollaborationRecommendation> Recommendations { get; init; }
        public required List<PlatformActorId> OtherStudioHosts { get; init; }

        // Writes the InApp rows the way the outbox would and registers the recommendation as Open.
        public async Task<NotificationRequest> InAppAsync(CollaborationRecommendation recommendation)
        {
            await Handler.HandleAsync(AMessage(recommendation), CancellationToken.None);
            Recommendations[recommendation.Id] = recommendation;
            return Written.First(r => r.Channel == NotificationChannel.InApp);
        }
    }

    private static Harness Build(string? recommenderName = "Anna", IReadOnlyList<PlatformActorId>? hosts = null)
    {
        var written = new List<NotificationRequest>();
        var studioHosts = (hosts ?? [HostOne]).ToList();
        var otherStudioHosts = new List<PlatformActorId>();

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ci => written.Any(w => w.RecipientRef == ci.ArgAt<string>(1) && w.CorrelationKey == ci.ArgAt<string>(2)
                && w.Channel == ci.ArgAt<NotificationChannel>(3) && w.TemplateKey == ci.ArgAt<string>(4)));
        notifications.ExistsAnyStatusForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ci => written.Any(w => w.RecipientRef == ci.ArgAt<string>(1) && w.CorrelationKey == ci.ArgAt<string>(2)
                && w.Channel == ci.ArgAt<NotificationChannel>(3) && w.TemplateKey == ci.ArgAt<string>(4)));
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                written.Add(ci.ArgAt<NotificationRequest>(0));
                return Task.FromResult(true);
            });
        notifications.GetByRecipientRefsAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<IReadOnlyList<NotificationRequest>>(
                written.Where(w => ci.ArgAt<IReadOnlyCollection<string>>(0).Contains(w.RecipientRef)).ToList()));

        var students = Substitute.For<IStudentProfileRepository>();
        students.FindByActorAsync(Recommender, Arg.Any<CancellationToken>())
            .Returns(recommenderName is null ? null : StudentProfile.Provision(Recommender, recommenderName));

        var practitioners = Substitute.For<IPractitionerProfileRepository>();
        practitioners.FindByActorAsync(Practitioner, Arg.Any<CancellationToken>())
            .Returns(PractitionerProfile.Create(Practitioner, "Ірина Коваль"));

        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(Studio, Arg.Any<CancellationToken>()).Returns(Tenant.Create(Studio, "Синтез", "syntez"));

        var hostLister = Substitute.For<ITenantHostLister>();
        hostLister.ListHostActorsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<IReadOnlyList<PlatformActorId>>(
                ci.ArgAt<TenantId>(0) == Studio ? studioHosts : ci.ArgAt<TenantId>(0) == OtherStudio ? otherStudioHosts : []));

        var recommendations = new Dictionary<CollaborationRecommendationId, CollaborationRecommendation>();
        var recommendationRepo = Substitute.For<ICollaborationRecommendationRepository>();
        recommendationRepo.GetOpenRecommendedBetweenAsync(
                Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<IReadOnlyList<CollaborationRecommendation>>(
                recommendations.Values
                    .Where(r => r.Status == RecommendationStatus.Open
                        && r.RecommendedAtUtc >= ci.ArgAt<DateTimeOffset>(0) && r.RecommendedAtUtc < ci.ArgAt<DateTimeOffset>(1))
                    .ToList()));

        var request = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var addressing = new CollaborationRecommendationAddressingResolver(hostLister);

        return new Harness
        {
            Handler = new CollaborationRecommendedNotificationHandler(
                students, practitioners, tenants, addressing, request,
                NullLogger<CollaborationRecommendedNotificationHandler>.Instance),
            Sweeper = new CollaborationRecommendationEmailFallbackSweeper(
                recommendationRepo, notifications, addressing, request,
                NullLogger<CollaborationRecommendationEmailFallbackSweeper>.Instance),
            Written = written,
            Recommendations = recommendations,
            OtherStudioHosts = otherStudioHosts,
        };
    }
}
