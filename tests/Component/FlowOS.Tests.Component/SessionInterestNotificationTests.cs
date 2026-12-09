using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6233 — SessionInterestRequested had ZERO consumers. These tests pin who is told, on which channel, and the
// rules that keep the Email fallback from ever reaching someone it should not: a read notification, a request
// that is no longer Open, a window already past, or a second check of the same request.
public sealed class SessionInterestNotificationTests
{
    private static readonly PlatformActorId Student = new(Guid.NewGuid());
    private static readonly PlatformActorId Practitioner = new(Guid.NewGuid());

    [Fact]
    public async Task Handler_WritesOneInAppNotification_ToThePractitioner_UnderThePlatformTenant()
    {
        var h = Build();
        var request = AnOpenRequest();

        await h.Handler.HandleAsync(AMessage(request), CancellationToken.None);

        var row = Assert.Single(h.Written);
        Assert.Equal(NotificationChannel.InApp, row.Channel);
        Assert.Equal($"actor:{Practitioner.Value}", row.RecipientRef);
        Assert.Equal(TenantId.Platform, row.TenantId);
        Assert.Equal(request.Id.Value.ToString(), row.CorrelationKey);
        Assert.Equal(SessionInterestRequestedNotificationHandler.TemplateKey, row.TemplateKey);
    }

    [Fact]
    public async Task Handler_NamesTheStudent_TheWindowOnTheStudiosClock_AndTheNote()
    {
        var h = Build();
        // Kyiv is +3 in September: 17:30Z is 20:30 on the studio's clock, on a UTC container too.
        var starts = new DateTimeOffset(DateTimeOffset.UtcNow.Year + 1, 9, 15, 17, 30, 0, TimeSpan.Zero);
        var request = AnOpenRequest(starts, note: "Mornings suit me");

        await h.Handler.HandleAsync(AMessage(request), CancellationToken.None);

        var p = Assert.Single(h.Written).Parameters;
        Assert.Equal("Anna", p["Name"]);
        Assert.Equal($"15.09.{starts.Year} 20:30", p["Window"]);
        Assert.Equal("Mornings suit me", p["Note"]);
    }

    // D52-X63l: a request to one teacher with no date still reaches them, saying days and part of day.
    [Fact]
    [UkCulture]
    public async Task Handler_ADatelessRequestToATeacher_IsWritten_WithItsDays()
    {
        var h = Build();
        var request = SessionInterestRequest.Seek(
            Student, Practitioner, new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null), SessionFormat.Group, null, null, new DateTimeOffset(2031, 3, 3, 9, 0, 0, TimeSpan.Zero));

        await h.Handler.HandleAsync(
            OutboxMessage.For(
                TenantId.Platform, typeof(SessionInterestRequested).FullName!,
                JsonSerializer.Serialize(Assert.Single(request.DomainEvents)), request.RequestedAtUtc),
            CancellationToken.None);

        Assert.Equal("вт · вечір", Assert.Single(h.Written).Parameters["Window"]);
    }

    // #12147 layer 2b, D52-X63e (1): the card lands on the list the request is answered in, not on the default destination.
    // #12147 layer 2b, D52-X63e (1): a request to «Усім викладачам» has no addressee — nobody is told of it alone, and the drain
    // must not retry it either, so it is handled with nothing written.
    [Fact]
    public async Task Handler_ARequestToAllTeachers_WritesNothing()
    {
        var h = Build();
        var toAll = SessionInterestRequest.Seek(
            Student, null, new SeekWhen(SeekDays.Monday, PartsOfDay.Evening, null), SessionFormat.Group, null, null, new DateTimeOffset(2031, 3, 3, 9, 0, 0, TimeSpan.Zero));

        await h.Handler.HandleAsync(AMessage(toAll), CancellationToken.None);

        Assert.Empty(h.Written);
    }

    // D52-X63l: the push goes to the teacher's device at once and carries neither the student's name nor their note.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task Handler_PushesTheTeacher_OnlyWithSeekOn_NamingNobody(bool seekOn, int pushes)
    {
        var h = Build(seekOn: seekOn, hasDevice: true);

        await h.Handler.HandleAsync(AMessage(AnOpenRequest(note: "Anna here, mornings")), CancellationToken.None);

        var pushed = h.Written.Where(r => r.Channel == NotificationChannel.WebPush).ToList();
        Assert.Equal(pushes, pushed.Count);
        Assert.All(pushed, r =>
        {
            Assert.Equal($"actor:{Practitioner.Value}", r.RecipientRef);
            Assert.DoesNotContain("Name", r.Parameters.Keys);
            Assert.DoesNotContain("Note", r.Parameters.Keys);
            Assert.Contains(NotificationParameterKeys.TargetRoute, r.Parameters.Keys);
        });
        Assert.Single(h.Written, r => r.Channel == NotificationChannel.InApp);
    }

    [Fact]
    public async Task Handler_LinksToTheInboxSubView()
    {
        var h = Build();

        await h.Handler.HandleAsync(AMessage(AnOpenRequest()), CancellationToken.None);

        var route = Assert.Single(h.Written).Parameters[NotificationParameterKeys.TargetRoute];
        Assert.Equal($"/me/feed?group={FeedGroupPolicy.BookingsId}&view={FeedGroupPolicy.ViewInterest}", route);
        // The stored route WINS over the template key (NotificationTarget.Resolve) — the resolved destination,
        // not just the stored string, is what the card opens.
        Assert.Equal(route, NotificationTarget.Resolve(SessionInterestRequestedNotificationHandler.TemplateKey, route));
    }

    // The Email fallback carries the SAME parameters, so the letter's link goes to the same place.
    [Fact]
    public async Task Fallback_Email_CarriesTheSameInboxRoute()
    {
        var h = Build();
        var inApp = await h.InAppAsync(AnOpenRequest());

        await h.Sweeper.SweepAsync(inApp.RequestedAtUtc + SessionInterestEmailFallbackSweeper.Delay, CancellationToken.None);

        var email = Assert.Single(h.Written, r => r.Channel == NotificationChannel.Email);
        Assert.Equal(inApp.Parameters[NotificationParameterKeys.TargetRoute], email.Parameters[NotificationParameterKeys.TargetRoute]);
    }

    [Fact]
    public async Task Handler_AStudentWithNoProfile_OmitsTheNameRatherThanSendingABlankOne()
    {
        var h = Build(studentName: null);

        await h.Handler.HandleAsync(AMessage(AnOpenRequest()), CancellationToken.None);

        var p = Assert.Single(h.Written).Parameters;
        Assert.DoesNotContain("Name", p.Keys);
        Assert.DoesNotContain("Note", p.Keys);
        Assert.Contains("Window", p.Keys);
    }

    [Fact]
    public async Task Handler_ARedeliveredMessage_WritesNothingNew()
    {
        var h = Build();
        var message = AMessage(AnOpenRequest());

        await h.Handler.HandleAsync(message, CancellationToken.None);
        await h.Handler.HandleAsync(message, CancellationToken.None);

        Assert.Single(h.Written);
    }

    [Fact]
    public void Handler_SubscribesToSessionInterestRequested() =>
        Assert.Equal(typeof(SessionInterestRequested).FullName, Build().Handler.EventType);

    [Fact]
    public async Task Fallback_AnUnreadNotificationOnAnOpenRequest_GetsExactlyOneEmail_EvenWhenChecked_Again()
    {
        var h = Build();
        var request = AnOpenRequest();
        var inApp = await h.InAppAsync(request);

        var first = await h.Sweeper.SweepAsync(inApp.RequestedAtUtc + SessionInterestEmailFallbackSweeper.Delay, CancellationToken.None);
        var second = await h.Sweeper.SweepAsync(inApp.RequestedAtUtc + SessionInterestEmailFallbackSweeper.Delay.Add(TimeSpan.FromMinutes(15)), CancellationToken.None);

        Assert.Equal(1, first);
        Assert.Equal(0, second);
        var email = Assert.Single(h.Written, r => r.Channel == NotificationChannel.Email);
        Assert.Equal(inApp.RecipientRef, email.RecipientRef);
        Assert.Equal(TenantId.Platform, email.TenantId);
        Assert.Equal(inApp.CorrelationKey, email.CorrelationKey);
        Assert.Equal("Anna", email.Parameters["Name"]);
    }

    [Fact]
    public async Task Fallback_BeforeTheDelay_SendsNothing()
    {
        var h = Build();
        var inApp = await h.InAppAsync(AnOpenRequest());

        await h.Sweeper.SweepAsync(inApp.RequestedAtUtc + SessionInterestEmailFallbackSweeper.Delay - TimeSpan.FromMinutes(1), CancellationToken.None);

        Assert.DoesNotContain(h.Written, r => r.Channel == NotificationChannel.Email);
    }

    [Fact]
    public async Task Fallback_ANotificationTheyRead_GetsNoEmail()
    {
        var h = Build();
        var inApp = await h.InAppAsync(AnOpenRequest());
        inApp.MarkRead(DateTimeOffset.UtcNow);

        await h.Sweeper.SweepAsync(inApp.RequestedAtUtc + SessionInterestEmailFallbackSweeper.Delay, CancellationToken.None);

        Assert.DoesNotContain(h.Written, r => r.Channel == NotificationChannel.Email);
    }

    [Theory]
    [InlineData("acknowledge")]
    [InlineData("decline")]
    [InlineData("withdraw")]
    public async Task Fallback_ARequestThatIsNoLongerOpen_GetsNoEmail(string resolution)
    {
        var h = Build();
        var request = AnOpenRequest();
        var inApp = await h.InAppAsync(request);
        var now = DateTimeOffset.UtcNow;
        switch (resolution)
        {
            case "acknowledge": request.Acknowledge(now); break;
            case "decline": request.Decline(now); break;
            default: request.Withdraw(now); break;
        }

        await h.Sweeper.SweepAsync(inApp.RequestedAtUtc + SessionInterestEmailFallbackSweeper.Delay, CancellationToken.None);

        Assert.DoesNotContain(h.Written, r => r.Channel == NotificationChannel.Email);
    }

    [Fact]
    public async Task Fallback_AWindowAlreadyPast_GetsNoEmail()
    {
        var h = Build();
        var request = AnOpenRequest(DateTimeOffset.UtcNow.AddHours(1));
        var inApp = await h.InAppAsync(request);

        await h.Sweeper.SweepAsync(request.Window!.Value.StartsAt.AddMinutes(1), CancellationToken.None);

        Assert.DoesNotContain(h.Written, r => r.Channel == NotificationChannel.Email);
    }

    // A request for a session two hours away must not wait the full delay: the Email is due half-way, so it
    // lands while the session is still ahead of the reader.
    [Fact]
    public void DueAt_IsCappedAtHalfwayToTheWindow_ForANearRequest()
    {
        var at = new DateTimeOffset(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);

        Assert.Equal(at.AddHours(1), SessionInterestEmailFallbackSweeper.DueAt(at, at.AddHours(2)));
        Assert.Equal(at + SessionInterestEmailFallbackSweeper.Delay, SessionInterestEmailFallbackSweeper.DueAt(at, at.AddDays(7)));
        // D52-X63l: a request with no date is mailed 48 hours after it was sent.
        Assert.Equal(TimeSpan.FromHours(48), SessionInterestEmailFallbackSweeper.DueAt(at, null) - at);
    }

    // #12493 — a request that names a studio and no teacher is the request «до студії»: every host of that studio is told, under the studio's own tenant.
    [Fact]
    public async Task ARequestToAStudio_TellsEveryHostOfIt_UnderTheStudiosTenant()
    {
        var studio = new TenantId(Guid.NewGuid());
        var hostA = PlatformActorId.New();
        var hostB = PlatformActorId.New();
        var lister = Substitute.For<FlowOS.Web.Attendance.ITenantHostLister>();
        lister.ListHostActorsAsync(studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<PlatformActorId>>([hostA, hostB]));
        var h = Build(hosts: lister);
        var request = ToAStudio(studio);

        await h.Handler.HandleAsync(AStudioMessage(request, studio), CancellationToken.None);

        Assert.Equal([$"actor:{hostA.Value}", $"actor:{hostB.Value}"], h.Written.Select(r => r.RecipientRef).OrderBy(r => r == $"actor:{hostA.Value}" ? 0 : 1));
        Assert.All(h.Written, r =>
        {
            Assert.Equal(studio, r.TenantId);
            Assert.Equal(NotificationChannel.InApp, r.Channel);
            Assert.Equal(request.Id.Value.ToString(), r.CorrelationKey);
        });
    }

    [Fact]
    public async Task ARequestToAStudioWithNoHostAccount_ToldNobody_AndARequestWithNoStudioEither()
    {
        var studio = new TenantId(Guid.NewGuid());
        var lister = Substitute.For<FlowOS.Web.Attendance.ITenantHostLister>();
        lister.ListHostActorsAsync(studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<PlatformActorId>>([]));
        var h = Build(hosts: lister);

        await h.Handler.HandleAsync(AStudioMessage(ToAStudio(studio), studio), CancellationToken.None);
        await h.Handler.HandleAsync(AStudioMessage(ToAStudio(null), null), CancellationToken.None);

        Assert.Empty(h.Written);
    }

    private static readonly DateTimeOffset AStudioRequestAt = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);

    private static SessionInterestRequest ToAStudio(TenantId? studio) =>
        SessionInterestRequest.Seek(Student, null, new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null), SessionInterestRequest.DefaultFormat, null, studio, AStudioRequestAt);

    private static OutboxMessage AStudioMessage(SessionInterestRequest request, TenantId? studio) =>
        OutboxMessage.For(
            TenantId.Platform,
            typeof(SessionInterestRequested).FullName!,
            JsonSerializer.Serialize(new SessionInterestRequested(
                request.Id, request.StudentId, null, null, SessionInterestRequest.DefaultFormat, null, studio?.Value, AStudioRequestAt)),
            AStudioRequestAt);

    private static SessionInterestRequest AnOpenRequest(DateTimeOffset? starts = null, string? note = null) =>
        SessionInterestRequest.Request(
            Student, Practitioner, new RequestedWindow(starts ?? DateTimeOffset.UtcNow.AddDays(10)), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, note, null, DateTimeOffset.UtcNow);

    private static OutboxMessage AMessage(SessionInterestRequest request) =>
        OutboxMessage.For(
            TenantId.Platform,
            typeof(SessionInterestRequested).FullName!,
            JsonSerializer.Serialize(new SessionInterestRequested(
                request.Id, request.StudentId, request.PractitionerId, request.Window, SessionInterestRequest.DefaultFormat, request.Note, null, DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    private sealed class Harness
    {
        public required SessionInterestRequestedNotificationHandler Handler { get; init; }
        public required SessionInterestEmailFallbackSweeper Sweeper { get; init; }
        public required List<NotificationRequest> Written { get; init; }

        public async Task<NotificationRequest> InAppAsync(SessionInterestRequest request)
        {
            await Handler.HandleAsync(AMessage(request), CancellationToken.None);
            Requests[request.Id] = request;
            return Written.Single(r => r.Channel == NotificationChannel.InApp);
        }

        public required Dictionary<SessionInterestRequestId, SessionInterestRequest> Requests { get; init; }
    }

    private static Harness Build(string? studentName = "Anna", bool seekOn = true, bool hasDevice = false, FlowOS.Web.Attendance.ITenantHostLister? hosts = null)
    {
        var releases = Substitute.For<IReleaseFlagGate>();
        releases.IsEnabled(ReleaseFlags.RelationshipsSeek).Returns(seekOn);
        var devices = Substitute.For<IPushSubscriptionRepository>();
        IReadOnlyList<PushSubscription> registered = hasDevice
            ? [PushSubscription.Register(Practitioner, "https://push.example/1", "key", "auth", null, DateTimeOffset.UnixEpoch)]
            : [];
        devices.GetByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(registered);

        var written = new List<NotificationRequest>();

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
        notifications.GetUnreadAsync(
            Arg.Any<TenantId>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<IReadOnlyList<NotificationRequest>>(
                written.Where(w => !w.IsRead && w.Channel == ci.ArgAt<NotificationChannel>(1) && w.TemplateKey == ci.ArgAt<string>(2)
                    && w.RequestedAtUtc >= ci.ArgAt<DateTimeOffset>(3) && w.RequestedAtUtc < ci.ArgAt<DateTimeOffset>(4)).ToList()));

        var students = Substitute.For<IStudentProfileRepository>();
        students.FindByActorAsync(Student, Arg.Any<CancellationToken>())
            .Returns(studentName is null ? null : StudentProfile.Provision(Student, studentName));

        var requests = new Dictionary<SessionInterestRequestId, SessionInterestRequest>();
        var requestRepo = Substitute.For<ISessionInterestRequestRepository>();
        requestRepo.FindAsync(Arg.Any<SessionInterestRequestId>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(requests.GetValueOrDefault(ci.ArgAt<SessionInterestRequestId>(0))));

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return new Harness
        {
            Handler = new SessionInterestRequestedNotificationHandler(
                students, request, new StudioTime(new ConfigurationBuilder().Build()),
                new HostPushRequester(request, devices, TimeProvider.System, NullLogger<HostPushRequester>.Instance), hosts ?? Substitute.For<FlowOS.Web.Attendance.ITenantHostLister>(), releases,
                NullLogger<SessionInterestRequestedNotificationHandler>.Instance),
            Sweeper = new SessionInterestEmailFallbackSweeper(
                notifications, requestRepo, request, NullLogger<SessionInterestEmailFallbackSweeper>.Instance),
            Written = written,
            Requests = requests,
        };
    }
}
