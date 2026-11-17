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
        IPrivacyRequestRepository Repository,
        UnansweredPrivacyRequestSweepWorker Worker);

    private static Fixture Build(params Guid[] admins) => Build(throwOnTemplateKey: null, admins);

    /// <param name="throwOnTemplateKey">
    /// Make the notification store throw a NON-domain exception for this template — the shape
    /// PlatformAdminAlerter does NOT swallow (it catches only a domain code), so it escapes mid-fan-out
    /// after an earlier administrator was already told.
    /// </param>
    private static Fixture Build(string? throwOnTemplateKey, params Guid[] admins)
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
                if (n.TemplateKey == throwOnTemplateKey)
                    throw new InvalidOperationException("the database said no");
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

        // #4621 — mirrors GetAwaitingEscalationAsync: open, never escalated, old enough. The never-escalated
        // test is an equality on null and not a comparison, exactly as the SQL is, so a test rewritten into
        // `EscalatedAtUtc < x` here would go green against a repository that silently finds nothing.
        repository.GetAwaitingEscalationAsync(Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var requestedBefore = ci.ArgAt<DateTimeOffset>(0);
                return Task.FromResult<IReadOnlyList<PrivacyRequestAwaitingEscalation>>(
                [
                    .. stored
                        .Where(r => r.Status == PrivacyRequestStatus.Requested)
                        .Where(r => r.EscalatedAtUtc is null)
                        .Where(r => r.RequestedAtUtc <= requestedBefore)
                        .OrderBy(r => r.RequestedAtUtc)
                        .Select(r => new PrivacyRequestAwaitingEscalation(r.Id, r.RequestType, r.RequestedAtUtc))
                ]);
            });

        var adminResolver = Substitute.For<IPlatformAdminResolver>();
        adminResolver.ResolveAdminActorsAsync(Arg.Any<CancellationToken>())
            .Returns(admins.Select(id => new PlatformActorId(id)).ToList());

        var requestNotification = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var services = new ServiceCollection()
            .AddScoped(_ => new GetUnalertedPrivacyRequestsQueryHandler(repository))
            .AddScoped(_ => new GetPrivacyRequestsAwaitingEscalationQueryHandler(repository))
            .AddScoped(_ => new PrivacyRequestAdminAlerter(
                new PlatformAdminAlerter(
                    requestNotification, adminResolver, NullLogger<PlatformAdminAlerter>.Instance),
                new MarkPrivacyRequestAlertedHandler(repository),
                new MarkPrivacyRequestEscalatedHandler(repository)))
            .BuildServiceProvider();

        return new Fixture(
            attempted,
            stored,
            repository,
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
        var request = ARequestNotYetEscalatable(fixture, PrivacyRequestType.AccountDeletion);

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
        ARequestNotYetEscalatable(fixture, PrivacyRequestType.DataExport);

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
        var request = ARequestNotYetEscalatable(fixture, PrivacyRequestType.DataExport);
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
        var request = ARequestNotYetEscalatable(fixture, PrivacyRequestType.DataExport);
        request.MarkAdministratorsAlerted(
            DateTimeOffset.UtcNow - UnansweredPrivacyRequestSweepWorker.ReminderInterval - TimeSpan.FromHours(1));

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
        request.CompleteForTest("operator@flowos.app", note: null, DateTimeOffset.UtcNow);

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

    [Fact]
    public async Task ARequestCrossingTheEscalationAge_IsEscalated_NotMerelyReminded()
    {
        // The failure this closes: the queue coloured a row red on day 30 — the day the promise was
        // already broken — and the only signal before that was the seventh copy of the same reminder.
        var admin = Guid.NewGuid();
        var fixture = Build(admin);
        var request = ARequestMadeDaysAgo(fixture, 22, PrivacyRequestType.DataExport);

        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.Equal(2, fixture.Attempted.Count);
        Assert.All(fixture.Attempted, a => Assert.Equal($"actor:{admin}", a.RecipientRef));
        Assert.All(fixture.Attempted, a =>
            Assert.Equal(PrivacyNotificationTemplateKeys.ExportOverdueEscalation, a.TemplateKey));

        // Distinct from the reminder is the whole point: a repeat of privacy.export_pending_reminder
        // would arrive as the copy the reader has already learned to skim.
        Assert.DoesNotContain(fixture.Attempted, a => a.TemplateKey == PrivacyNotificationTemplateKeys.ExportPendingReminder);

        // Routed the way every other platform alert is — both channels, not the admin queue only.
        Assert.Contains(fixture.Attempted, a => a.Channel == NotificationChannel.Email);
        Assert.Contains(fixture.Attempted, a => a.Channel == NotificationChannel.InApp);

        Assert.NotNull(request.EscalatedAtUtc);
        Assert.NotNull(request.AdministratorsAlertedAtUtc);
    }

    [Fact]
    public async Task AnAccountDeletionCrossingTheEscalationAge_EscalatesUnderItsOwnObligation()
    {
        var fixture = Build(Guid.NewGuid());
        ARequestMadeDaysAgo(fixture, 40, PrivacyRequestType.AccountDeletion);

        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.All(fixture.Attempted, a =>
            Assert.Equal(PrivacyNotificationTemplateKeys.DeletionOverdueEscalation, a.TemplateKey));
    }

    [Fact]
    public async Task ARequestYoungerThanTheEscalationAge_IsNotEscalated()
    {
        // Written against the constant rather than against 20: an escalation fired early is a promise
        // broken in the other direction — the alert that means "act now" arriving while there is a week
        // of ordinary reminder cadence left.
        var fixture = Build(Guid.NewGuid());
        var request = ARequestMadeDaysAgo(
            fixture, (int)UnansweredPrivacyRequestSweepWorker.EscalationAge.TotalDays - 2, PrivacyRequestType.DataExport);

        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.Null(request.EscalatedAtUtc);
        Assert.DoesNotContain(fixture.Attempted, a => a.TemplateKey == PrivacyNotificationTemplateKeys.ExportOverdueEscalation);
    }

    [Fact]
    public async Task AnAlreadyEscalatedRequest_IsNeverEscalatedTwice()
    {
        // Not a duplicate-row question. The email channel's uniqueness index only counts a still-Requested
        // row, so a second attempt after the first was SENT produces a second email — the stamp, not the
        // correlation key, is what makes "once" true, and this is the test that would catch its removal.
        var fixture = Build(Guid.NewGuid());
        ARequestMadeDaysAgo(fixture, 25, PrivacyRequestType.DataExport);

        await fixture.Worker.RunCycleAsync(CancellationToken.None);
        var afterFirst = fixture.Attempted.Count(a => a.TemplateKey == PrivacyNotificationTemplateKeys.ExportOverdueEscalation);

        // A tick a full reminder window later: the reminder pass is due again, the escalation is not.
        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.Equal(2, afterFirst);
        Assert.Equal(afterFirst, fixture.Attempted.Count(a => a.TemplateKey == PrivacyNotificationTemplateKeys.ExportOverdueEscalation));
    }

    [Fact]
    public async Task ARequestResolvedBeforeTheEscalationAge_IsNeverEscalated()
    {
        var fixture = Build(Guid.NewGuid());
        var request = ARequestMadeDaysAgo(fixture, 40, PrivacyRequestType.DataExport);
        request.CompleteForTest("operator@flowos.app", note: null, DateTimeOffset.UtcNow, artifactReference: "s3://exports/x.zip");

        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.Empty(fixture.Attempted);
        Assert.Null(request.EscalatedAtUtc);
    }

    [Fact]
    public async Task AnEscalatedRequest_IsNotAlsoRemindedAboutInTheSameCycle()
    {
        // Two messages in the same minute read as a duplicate, and the escalation is the one that loses:
        // whichever arrives second is the one that gets skimmed.
        var fixture = Build(Guid.NewGuid());
        ARequestMadeDaysAgo(fixture, 40, PrivacyRequestType.DataExport);

        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.DoesNotContain(fixture.Attempted, a => a.TemplateKey == PrivacyNotificationTemplateKeys.ExportPendingReminder);
    }

    [Fact]
    public async Task WithNobodyHoldingTheRole_TheEscalationStaysOwed()
    {
        // The one message of its life must not be spent on an empty room.
        var fixture = Build();
        var request = ARequestMadeDaysAgo(fixture, 25, PrivacyRequestType.DataExport);

        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.Empty(fixture.Attempted);
        Assert.Null(request.EscalatedAtUtc);
    }

    [Fact]
    public void TheEscalationLeavesRoomInsideThePromise()
    {
        // The relationship the whole task is about, asserted rather than described: an alert fired AT the
        // deadline is an alert raised after it is too late to act on.
        Assert.True(PrivacyResponseDeadlines.Escalation < PrivacyResponseDeadlines.FulfilmentPromise);
        Assert.True(PrivacyResponseDeadlines.RemainingAtEscalation >= TimeSpan.FromDays(7));
    }

    [Fact]
    public async Task WhenTheEscalationSelectionFails_TheReminderPassStillRuns()
    {
        // The escalation is the NEWER pass, and a new pass must not be able to silence the one that was
        // already load-bearing. Without its own catch, a DB blip in the escalation query propagates out
        // of the tick and no reminder goes out that cycle.
        var fixture = Build(Guid.NewGuid());
        ARequestNotYetEscalatable(fixture, PrivacyRequestType.DataExport);
        fixture.Repository
            .GetAwaitingEscalationAsync(Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<PrivacyRequestAwaitingEscalation>>>(_ => throw new InvalidOperationException("the database said no"));

        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.Equal(2, fixture.Attempted.Count);
        Assert.All(fixture.Attempted, a =>
            Assert.Equal(PrivacyNotificationTemplateKeys.ExportPendingReminder, a.TemplateKey));
    }

    [Fact]
    public async Task WhenAnEscalationThrowsMidFanOut_TheSameRequestIsNotAlsoRemindedThisCycle()
    {
        // PlatformAdminAlerter swallows only a DOMAIN refusal, so a store failure escapes after the first
        // administrator was already told — and the stamp is then skipped. If the reminder pass keyed only
        // on that stamp, the same person would get a routine reminder about the same request minutes
        // later: the duplicate the pass ordering exists to prevent, reached through a failure.
        var fixture = Build(PrivacyNotificationTemplateKeys.ExportOverdueEscalation, Guid.NewGuid());
        var request = ARequestMadeDaysAgo(fixture, 40, PrivacyRequestType.DataExport);

        await fixture.Worker.RunCycleAsync(CancellationToken.None);

        Assert.Null(request.EscalatedAtUtc);
        Assert.Empty(fixture.Attempted);
    }

    private static PrivacyRequest ARequestMadeDaysAgo(Fixture fixture, int days, PrivacyRequestType requestType)
    {
        var request = PrivacyRequest.Request(
            new PlatformActorId(Guid.NewGuid()), requestType, DateTimeOffset.UtcNow - TimeSpan.FromDays(days));
        fixture.Requests.Add(request);
        return request;
    }

    // #4621 — the reminder tests are about the cadence pass, and a request old enough to ALSO escalate
    // would have its alert clock stamped by the escalation, changing what they measure. Half the
    // escalation age rather than a literal: the day somebody moves the constant, these tests move with it
    // instead of failing for a reason that has nothing to do with reminders.
    private static PrivacyRequest ARequestNotYetEscalatable(Fixture fixture, PrivacyRequestType requestType)
        => ARequestMadeDaysAgo(
            fixture, (int)(UnansweredPrivacyRequestSweepWorker.EscalationAge.TotalDays / 2), requestType);
}
