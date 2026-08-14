using System.Diagnostics.Metrics;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Platform;
using FlowOS.Web.Privacy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3915 — the arrival alert fires once, from the outbox, and three states walk straight past it: a request
// that arrived while nobody held a platform admin role, a request whose alert was seen and forgotten, and
// every request created before those consumers shipped. The sweep is what covers all three, so these tests
// are about the two properties that decide whether it helps or harms: it must FIND the untold request, and
// it must not page the same people about it on every tick.
public sealed class UnansweredPrivacyRequestSweepTests
{
    private sealed record Attempt(string RecipientRef, string TemplateKey, string CorrelationKey, NotificationChannel Channel);

    // Attempted and Requests are the LIVE lists the substitutes read and write, not copies of them.
    private sealed record Fixture(
        List<Attempt> Attempted,
        List<PrivacyRequest> Requests,
        UnansweredPrivacyRequestSweepWorker Worker);

    private static Fixture Build(params Guid[] admins)
    {
        var attempted = new List<Attempt>();
        var stored = new List<PrivacyRequest>();
        var existing = new HashSet<string>(StringComparer.Ordinal);

        // Mirrors the real guard: the database refuses a (tenant, recipient, correlation, channel,
        // template) already requested. Without it, "does a second tick send a second reminder?" would be
        // asked of a component that cannot say no.
        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var n = ci.ArgAt<NotificationRequest>(0);
                attempted.Add(new Attempt(n.RecipientRef, n.TemplateKey, n.CorrelationKey, n.Channel));
                return Task.FromResult(existing.Add($"{n.TenantId}|{n.RecipientRef}|{n.CorrelationKey}|{n.Channel}|{n.TemplateKey}"));
            });

        var repository = Substitute.For<IPrivacyRequestRepository>();
        repository.GetUnalertedAsync(Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var alertedBefore = ci.ArgAt<DateTimeOffset>(0);
                return Task.FromResult<IReadOnlyList<UnalertedPrivacyRequest>>(
                [
                    .. stored
                        .Where(r => r.Status == PrivacyRequestStatus.Requested)
                        .Where(r => r.AdministratorsAlertedAtUtc is null || r.AdministratorsAlertedAtUtc < alertedBefore)
                        .OrderBy(r => r.RequestedAtUtc)
                        .Select(r => new UnalertedPrivacyRequest(r.Id, r.RequestType, r.RequestedAtUtc))
                ]);
            });
        repository.FindByIdAsync(Arg.Any<PrivacyRequestId>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(stored.FirstOrDefault(r => r.Id == ci.ArgAt<PrivacyRequestId>(0))));

        var adminResolver = Substitute.For<IPlatformAdminResolver>();
        adminResolver.ResolveAdminActorsAsync(Arg.Any<CancellationToken>())
            .Returns(admins.Select(id => new PlatformActorId(id)).ToList());

        var requestNotification = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>());

        var services = new ServiceCollection()
            .AddScoped(_ => new GetUnalertedPrivacyRequestsQueryHandler(repository))
            .AddScoped(_ => new PrivacyRequestAdminAlerter(
                new PlatformAdminAlerter(
                    requestNotification, adminResolver, NullLogger<PlatformAdminAlerter>.Instance),
                new MarkPrivacyRequestAlertedHandler(repository)))
            .BuildServiceProvider();

        return new Fixture(
            attempted,
            stored,
            new UnansweredPrivacyRequestSweepWorker(
                HeartbeatContext(),
                services.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<UnansweredPrivacyRequestSweepWorker>.Instance));
    }

    // The test drives RunCycleAsync directly, never the timer loop, so the heartbeat only has to satisfy
    // PeriodicWorker's constructor — which resolves this worker's own registration by type (#3948).
    private static WorkerHeartbeatContext HeartbeatContext()
    {
        var registration = new WorkerHeartbeatRegistration(
            typeof(UnansweredPrivacyRequestSweepWorker),
            "privacy-unanswered-request-sweep",
            UnansweredPrivacyRequestSweepWorker.SweepInterval,
            WorkerHeartbeatServiceCollectionExtensions.StalenessThresholdFor(
                UnansweredPrivacyRequestSweepWorker.SweepInterval,
                WorkerHeartbeatServiceCollectionExtensions.DefaultStalenessFactor));

        var registry = new WorkerHeartbeatRegistry(
            TimeProvider.System,
            new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());

        return new WorkerHeartbeatContext(registry, [registration]);
    }

    [Fact]
    public async Task ARequestNobodyWasEverToldAbout_IsAlerted()
    {
        // The empty-room case, and every request predating #3883's consumers: never alerted, so
        // AdministratorsAlertedAtUtc is null. A filter written as a bare `<` comparison drops exactly
        // these, silently, and the sweep would then only ever re-alert requests that had already been
        // alerted once — the opposite of its purpose.
        var admin = Guid.NewGuid();
        var fixture = Build(admin);
        var request = ARequestMadeDaysAgo(fixture, 40, PrivacyRequestType.AccountDeletion);

        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.Equal(2, fixture.Attempted.Count);
        Assert.All(fixture.Attempted, a => Assert.Equal($"actor:{admin}", a.RecipientRef));
        Assert.All(fixture.Attempted, a =>
            Assert.Equal(PrivacyNotificationTemplateKeys.DeletionPendingReminder, a.TemplateKey));
        Assert.Contains(fixture.Attempted, a => a.Channel == NotificationChannel.Email);
        Assert.Contains(fixture.Attempted, a => a.Channel == NotificationChannel.InApp);

        // Stamped, which is what stops the next tick repeating it.
        Assert.NotNull(request.AdministratorsAlertedAtUtc);
    }

    [Fact]
    public async Task ASecondTickInTheSameWindow_TellsNobodyAgain()
    {
        // The failure this test exists for is not "a duplicate row" — it is a legal-deadline alert that
        // becomes six-hourly mail and gets filtered into a folder, at which point the whole net is gone.
        var fixture = Build(Guid.NewGuid());
        ARequestMadeDaysAgo(fixture, 40, PrivacyRequestType.DataExport);

        await fixture.Worker.RunCycleAsync(CancellationToken.None);
        var afterFirst = fixture.Attempted.Count;
        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.Equal(2, afterFirst);
        Assert.Equal(afterFirst, fixture.Attempted.Count);
    }

    [Fact]
    public async Task ARequestAlertedInsideTheReminderInterval_IsNotSelectedAtAll()
    {
        // The cadence guard, checked where it lives — in the selection, not in the fan-out. A sweep that
        // selected the row and then declined to send would still have asked the notification module a
        // question per tick per request, and would depend on the duplicate index for its manners.
        var fixture = Build(Guid.NewGuid());
        var request = ARequestMadeDaysAgo(fixture, 40, PrivacyRequestType.DataExport);
        request.MarkAdministratorsAlerted(DateTimeOffset.UtcNow - TimeSpan.FromHours(1));

        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.Empty(fixture.Attempted);
    }

    [Fact]
    public async Task ARequestAlertedLongerAgoThanTheInterval_IsAlertedAgain_UnderANewCorrelation()
    {
        // The reminder must be able to arrive TWICE. Reusing one correlation key would be refused as a
        // duplicate forever on the in-app channel, whose guard ignores status by design — so every
        // reminder after the first would vanish, and nothing would look broken.
        var fixture = Build(Guid.NewGuid());
        var request = ARequestMadeDaysAgo(fixture, 40, PrivacyRequestType.DataExport);
        request.MarkAdministratorsAlerted(
            DateTimeOffset.UtcNow - UnansweredPrivacyRequestSweepWorker.ReminderInterval - TimeSpan.FromDays(1));

        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.Equal(2, fixture.Attempted.Count);
        Assert.All(fixture.Attempted, a => Assert.NotEqual(request.Id.Value.ToString(), a.CorrelationKey));
        Assert.All(fixture.Attempted, a => Assert.StartsWith($"{request.Id.Value}:reminder:", a.CorrelationKey));
    }

    [Fact]
    public async Task AResolvedRequest_IsNeverAlertedAbout()
    {
        var fixture = Build(Guid.NewGuid());
        var request = ARequestMadeDaysAgo(fixture, 40, PrivacyRequestType.AccountDeletion);
        request.Complete("operator@flowos.app", note: null, DateTimeOffset.UtcNow);

        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.Empty(fixture.Attempted);
    }

    [Fact]
    public async Task WithNobodyHoldingTheRole_TheRequestStaysUnstamped_SoALaterSweepFindsItAgain()
    {
        // The whole reason the stamp records the OUTCOME and not the attempt. Stamping here would mark a
        // request "told" whose alert reached an empty room, and granting somebody the role tomorrow would
        // surface nothing — which is the #3883 hole, reproduced by the mechanism meant to close it.
        var fixture = Build();
        var request = ARequestMadeDaysAgo(fixture, 40, PrivacyRequestType.DataExport);

        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.Empty(fixture.Attempted);
        Assert.Null(request.AdministratorsAlertedAtUtc);
    }

    private static PrivacyRequest ARequestMadeDaysAgo(Fixture fixture, int days, PrivacyRequestType requestType)
    {
        var request = PrivacyRequest.Request(
            new PlatformActorId(Guid.NewGuid()), requestType, DateTimeOffset.UtcNow - TimeSpan.FromDays(days));
        fixture.Requests.Add(request);
        return request;
    }
}
