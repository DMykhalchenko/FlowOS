// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Application.Ports;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Security;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4435) — pull
// sync and read-only conflict surfacing. SCOPE CUT (Q1, owner decision 2026-08-25): this surfaces a
// conflict indicator only — it never writes into Scheduling and never auto-cancels a session;
// booking-time enforcement is deferred to #4431.
public sealed class PractitionerCalendarPullSyncTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // A conflicts handler wired to no commitments at all (GetTeacherCommitmentsHandler short-circuits on
    // an empty instructor lookup before ever touching the slot repository) — good enough for the job
    // tests below, which only care that a Completed/Failed event fires with the right BusyBlocksDetected
    // count, not that conflict detection itself finds anything.
    private static GetPractitionerCalendarConflictsHandler NoOpConflictsHandler(FakeBusyBlockRepository blocks) =>
        new(
            new GetPractitionerCalendarBusyBlocksHandler(blocks),
            new GetTeacherCommitmentsHandler(
                new FakeStudioInstructorRepository([]),
                new FakeScheduleSlotRepository(ASlot(TenantId.New(), new StudioInstructorId(Guid.NewGuid()), Now.AddDays(1), Now.AddDays(1).AddHours(1)))),
            new FakePractitionerAvailabilityRepository());

    // #4570 — a connected integration whose stored expiry says the token is HEALTHY (an hour of life
    // left) while Google answers 401 anyway. That disagreement is the whole subject of this task: #4562's
    // proactive refresh reads the stored expiry, sees nothing wrong, and hands the dead token over.
    private static PractitionerIntegration ConnectedWithLiveLookingToken(PlatformActorId actorId)
    {
        var integration = PractitionerIntegration.Create(actorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();
        var payload = JsonSerializer.Serialize(
            new { AccessToken = "stale-access-token", RefreshToken = "refresh-token", ExpiresAtUtc = Now.AddHours(1) });
        integration.MarkConnected(OAuthCredential.From(new StubEncryption().Encrypt(payload, actorId)));
        return integration;
    }

    private static PractitionerIntegration Connected(PlatformActorId actorId)
    {
        var integration = PractitionerIntegration.Create(actorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();
        var payload = JsonSerializer.Serialize(new { AccessToken = "access-token" });
        integration.MarkConnected(OAuthCredential.From(new StubEncryption().Encrypt(payload, actorId)));
        return integration;
    }

    // Integration test: periodic pull-sync -> PractitionerCalendarBusyBlock round trip against a fake
    // IGoogleCalendarAdapter. The adapter itself is responsible for excluding FlowOS-tagged events from
    // ListBusyBlocksAsync's result (#4433, GoogleCalendarAdapterTests) — this job only ever sees, and
    // persists, whatever the adapter hands back, so a tagged event never reaches this test at all.
    [Fact]
    public async Task RunAsync_ConnectedIntegration_PersistsBusyBlocksFromTheAdapter()
    {
        var actorId = PlatformActorId.New();
        var integration = Connected(actorId);
        var integrations = new FakeIntegrationRepository([integration]);
        var blocks = new FakeBusyBlockRepository();
        var adapter = StubAdapter.Returning(new GoogleCalendarBusyBlock(Now.AddDays(1), Now.AddDays(1).AddHours(1)));

        var events = new FakeEventPublisher();
        var availability = new FakePractitionerAvailabilityRepository();
        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            adapter,
            Calls(integrations),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(availability),
            integrations,
            Tokens(integrations),
            events,
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var synced = await job.RunAsync(Now, CancellationToken.None);

        Assert.Equal(1, synced);
        var block = Assert.Single(blocks.All);
        Assert.Equal(integration.Id, block.PractitionerIntegrationId);
        Assert.Equal(actorId, block.ActorId);
        Assert.Equal(Now.AddDays(1), block.StartUtc);

        // The aggregate resolves through Syncing back to Connected on a clean run, not stuck mid-cycle.
        Assert.Equal(PractitionerIntegrationStatus.Connected, integration.Status);

        var completed = Assert.Single(events.Completed);
        Assert.Equal(actorId, completed.ActorId);
        Assert.Equal(integration.Id, completed.IntegrationId);
        Assert.Equal(1, completed.BusyBlocksDetected);
        Assert.Equal(0, completed.ConflictsDetected);
        Assert.Empty(events.Failed);

        // #4486 — the run also populates PractitionerAvailability (#4479) from the same busy blocks,
        // which is what makes #4480's PractitionerAvailabilityGuard non-inert (see the end-to-end test
        // below).
        var stored = await availability.GetByActorAsync(actorId, CancellationToken.None);
        Assert.NotNull(stored);
        var range = Assert.Single(stored!.Ranges);
        Assert.Equal(Now.AddDays(1), range.StartUtc);
        Assert.Equal(Now.AddDays(1).AddHours(1), range.EndUtc);
    }

    // #4570 — the REACTIVE half of the blueprint's "Google API 401 (token expired) | Attempt silent
    // refresh; on failure -> Degraded". The stored expiry says the token is alive; Google says 401. Before
    // this, that 401 was indistinguishable from a 500 at the call site (the status lived only in the
    // exception's message text) and the integration went straight to Degraded.
    [Fact]
    public async Task RunAsync_Google401_RefreshesOnceAndRetries_StaysConnected()
    {
        var actorId = PlatformActorId.New();
        var integration = ConnectedWithLiveLookingToken(actorId);
        var integrations = new FakeIntegrationRepository([integration]);
        var blocks = new FakeBusyBlockRepository();
        var adapter = StubAdapter.Unauthorized(1, new GoogleCalendarBusyBlock(Now.AddDays(1), Now.AddDays(1).AddHours(1)));
        var oauth = new CountingGoogleOAuthClient();
        var events = new FakeEventPublisher();

        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            adapter,
            Calls(integrations, RefreshingTokens(integrations, oauth)),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(new FakePractitionerAvailabilityRepository()),
            integrations,
            Tokens(integrations),
            events,
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var synced = await job.RunAsync(Now, CancellationToken.None);

        Assert.Equal(1, synced);
        Assert.Equal(1, oauth.RefreshCalls);
        Assert.Equal(2, adapter.CallCount);
        Assert.Equal(PractitionerIntegrationStatus.Connected, integration.Status);
        Assert.Single(blocks.All);
        Assert.Empty(events.Failed);
    }

    // The other half of the same rule: a 401 that SURVIVES the refresh is not refreshed again. Without
    // this the "one retry" above would be indistinguishable from a retry loop that merely happened to
    // stop when the stub ran out of failures.
    [Fact]
    public async Task RunAsync_Google401Twice_DoesNotRefreshAgain_AndDegrades()
    {
        var actorId = PlatformActorId.New();
        var integration = ConnectedWithLiveLookingToken(actorId);
        var integrations = new FakeIntegrationRepository([integration]);
        var blocks = new FakeBusyBlockRepository();
        var adapter = StubAdapter.Unauthorized(2, new GoogleCalendarBusyBlock(Now.AddDays(1), Now.AddDays(1).AddHours(1)));
        var oauth = new CountingGoogleOAuthClient();
        var events = new FakeEventPublisher();

        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            adapter,
            Calls(integrations, RefreshingTokens(integrations, oauth)),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(new FakePractitionerAvailabilityRepository()),
            integrations,
            Tokens(integrations),
            events,
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var synced = await job.RunAsync(Now, CancellationToken.None);

        Assert.Equal(0, synced);
        Assert.Equal(1, oauth.RefreshCalls);
        Assert.Equal(2, adapter.CallCount);
        Assert.Equal(PractitionerIntegrationStatus.Degraded, integration.Status);
        Assert.Empty(blocks.All);
        Assert.Single(events.Failed);
    }

    // A 401 whose refresh Google itself refuses (consent withdrawn, secret rotated): one refresh attempt,
    // no retry against Google at all, and Degraded — the case only a reconnect can clear.
    [Fact]
    public async Task RunAsync_Google401_RefreshRefused_DegradesWithoutRetrying()
    {
        var actorId = PlatformActorId.New();
        var integration = ConnectedWithLiveLookingToken(actorId);
        var integrations = new FakeIntegrationRepository([integration]);
        var blocks = new FakeBusyBlockRepository();
        var adapter = StubAdapter.Unauthorized(1, new GoogleCalendarBusyBlock(Now.AddDays(1), Now.AddDays(1).AddHours(1)));
        var oauth = new CountingGoogleOAuthClient(refusesRefresh: true);
        var events = new FakeEventPublisher();

        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            adapter,
            Calls(integrations, RefreshingTokens(integrations, oauth)),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(new FakePractitionerAvailabilityRepository()),
            integrations,
            Tokens(integrations),
            events,
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var synced = await job.RunAsync(Now, CancellationToken.None);

        Assert.Equal(0, synced);
        Assert.Equal(1, oauth.RefreshCalls);
        Assert.Equal(1, adapter.CallCount);
        Assert.Equal(PractitionerIntegrationStatus.Degraded, integration.Status);
        Assert.Single(events.Failed);
    }

    // #4570 — the refresh SAVES, which commits the in-memory Syncing that StartSync set. So a retry that
    // throws something the wrapper does not model (a transport fault, a malformed response) must not
    // escape: the row would stay Syncing forever — invisible to GetAllConnectedAsync, refused by
    // StartSync, and never reachable by MarkDegraded again, with Settings showing neither Connected nor
    // Degraded. Degraded is recoverable by reconnecting; Syncing is recoverable by nothing.
    [Fact]
    public async Task RunAsync_Google401_ThenTransportFailureOnRetry_DegradesInsteadOfStrandingSyncing()
    {
        var actorId = PlatformActorId.New();
        var integration = ConnectedWithLiveLookingToken(actorId);
        var integrations = new FakeIntegrationRepository([integration]);
        var blocks = new FakeBusyBlockRepository();
        var oauth = new CountingGoogleOAuthClient();
        var events = new FakeEventPublisher();

        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            StubAdapter.UnauthorizedThenNetworkFailure(),
            Calls(integrations, RefreshingTokens(integrations, oauth)),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(new FakePractitionerAvailabilityRepository()),
            integrations,
            Tokens(integrations),
            events,
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var synced = await job.RunAsync(Now, CancellationToken.None);

        Assert.Equal(0, synced);
        Assert.Equal(1, oauth.RefreshCalls);
        Assert.Equal(PractitionerIntegrationStatus.Degraded, integration.Status);
        Assert.Single(events.Failed);
    }

    // #4746 — the Settings Retry button's entry point: Degraded -> Syncing (RetrySync) -> an immediate
    // sync attempt, not just a status flip left for a tick that will never come (GetAllConnectedAsync
    // only ever looks at Connected).
    [Fact]
    public async Task RetryAsync_FromDegraded_Succeeds_ReturnsSyncedAndReconnects()
    {
        var actorId = PlatformActorId.New();
        var integration = Connected(actorId);
        integration.StartSync();
        integration.MarkDegraded(IntegrationFailureReason.ProviderError);
        var integrations = new FakeIntegrationRepository([integration]);
        var blocks = new FakeBusyBlockRepository();
        var adapter = StubAdapter.Returning(new GoogleCalendarBusyBlock(Now.AddDays(1), Now.AddDays(1).AddHours(1)));
        var events = new FakeEventPublisher();

        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            adapter,
            Calls(integrations),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(new FakePractitionerAvailabilityRepository()),
            integrations,
            Tokens(integrations),
            events,
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var outcome = await job.RetryAsync(actorId, Now, CancellationToken.None);

        Assert.Equal(PractitionerCalendarRetryOutcome.Synced, outcome);
        Assert.Equal(PractitionerIntegrationStatus.Connected, integration.Status);
        Assert.Null(integration.DegradeReason);
        Assert.Single(blocks.All);
        Assert.Single(events.Completed);
    }

    // A retry that fails again must land back on Degraded, not strand the row in Syncing — same
    // requirement AttemptSyncAsync already guarantees for the periodic tick.
    [Fact]
    public async Task RetryAsync_AdapterFailsAgain_ReturnsStillDegraded()
    {
        var actorId = PlatformActorId.New();
        var integration = Connected(actorId);
        integration.StartSync();
        integration.MarkDegraded(IntegrationFailureReason.ProviderError);
        var integrations = new FakeIntegrationRepository([integration]);
        var blocks = new FakeBusyBlockRepository();
        var adapter = StubAdapter.FailingFor(integration.Id, new GoogleCalendarBusyBlock(Now.AddDays(1), Now.AddDays(1).AddHours(1)));
        var events = new FakeEventPublisher();

        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            adapter,
            Calls(integrations),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(new FakePractitionerAvailabilityRepository()),
            integrations,
            Tokens(integrations),
            events,
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var outcome = await job.RetryAsync(actorId, Now, CancellationToken.None);

        Assert.Equal(PractitionerCalendarRetryOutcome.StillDegraded, outcome);
        Assert.Equal(PractitionerIntegrationStatus.Degraded, integration.Status);
        Assert.Equal(IntegrationFailureReason.ProviderError, integration.DegradeReason);
        Assert.Single(events.Failed);
    }

    // The domain guard (RetrySync refuses non-Degraded) is the source of truth here — a Retry click
    // reaching this method from any other state means the UI is showing stale status, and that must
    // surface loudly rather than silently do nothing.
    [Fact]
    public async Task RetryAsync_WhenNotDegraded_Throws()
    {
        var actorId = PlatformActorId.New();
        var integration = Connected(actorId);
        var integrations = new FakeIntegrationRepository([integration]);
        var blocks = new FakeBusyBlockRepository();
        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            StubAdapter.Returning(),
            Calls(integrations),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(new FakePractitionerAvailabilityRepository()),
            integrations,
            Tokens(integrations),
            new FakeEventPublisher(),
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => job.RetryAsync(actorId, Now, CancellationToken.None));
        Assert.Equal("practitioner_integration.not_degraded", ex.Message);
    }

    [Fact]
    public async Task RetryAsync_NoIntegrationForActor_ReturnsNotFound()
    {
        var integrations = new FakeIntegrationRepository([]);
        var blocks = new FakeBusyBlockRepository();
        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            StubAdapter.Returning(),
            Calls(integrations),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(new FakePractitionerAvailabilityRepository()),
            integrations,
            Tokens(integrations),
            new FakeEventPublisher(),
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var outcome = await job.RetryAsync(PlatformActorId.New(), Now, CancellationToken.None);

        Assert.Equal(PractitionerCalendarRetryOutcome.NotFound, outcome);
    }

    // A refused refresh (consent withdrawn, secret rotated) must not reach the adapter at all — same
    // "reconnect required" convention as the periodic path, and RetrySync()'s in-memory Syncing must not
    // leak into a save the practitioner never asked for.
    [Fact]
    public async Task RetryAsync_RefreshRefused_ReturnsStillDegraded_WithoutCallingTheAdapter()
    {
        var actorId = PlatformActorId.New();
        var integration = ConnectedWithLiveLookingToken(actorId);
        integration.StartSync();
        integration.MarkDegraded(IntegrationFailureReason.ProviderError);
        // Force the stored expiry into the past so ResolveAsync attempts a refresh.
        var integrations = new FakeIntegrationRepository([integration]);
        var blocks = new FakeBusyBlockRepository();
        var adapter = StubAdapter.Returning(new GoogleCalendarBusyBlock(Now.AddDays(1), Now.AddDays(1).AddHours(1)));
        var oauth = new CountingGoogleOAuthClient(refusesRefresh: true);

        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            adapter,
            Calls(integrations),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(new FakePractitionerAvailabilityRepository()),
            integrations,
            RefreshingTokens(integrations, oauth),
            new FakeEventPublisher(),
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        // ConnectedWithLiveLookingToken's stored expiry is an hour out, so force the refresh path the same
        // way the reactive #4570 tests do: call far enough past the stored expiry that ResolveAsync refreshes.
        var outcome = await job.RetryAsync(actorId, Now.AddHours(2), CancellationToken.None);

        Assert.Equal(PractitionerCalendarRetryOutcome.StillDegraded, outcome);
        Assert.Equal(1, oauth.RefreshCalls);
        Assert.Equal(0, adapter.CallCount);
        Assert.Equal(IntegrationFailureReason.RefreshFailed, integration.DegradeReason);
    }

    [Fact]
    public async Task RunAsync_NoConnectedIntegrations_DoesNothing()
    {
        var blocks = new FakeBusyBlockRepository();
        var events = new FakeEventPublisher();
        var empty = new FakeIntegrationRepository([]);
        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(empty, Tokens(empty), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            StubAdapter.Returning(),
            Calls(empty),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(new FakePractitionerAvailabilityRepository()),
            new FakeIntegrationRepository([]),
            Tokens(new FakeIntegrationRepository([])),
            events,
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var synced = await job.RunAsync(Now, CancellationToken.None);

        Assert.Equal(0, synced);
        Assert.Empty(events.Completed);
        Assert.Empty(events.Failed);
    }

    // One integration's adapter failure must not abort the whole run.
    [Fact]
    public async Task RunAsync_OneIntegrationFails_OthersStillSync()
    {
        var actorA = PlatformActorId.New();
        var actorB = PlatformActorId.New();
        var integrationA = Connected(actorA);
        var integrationB = Connected(actorB);
        var integrations = new FakeIntegrationRepository([integrationA, integrationB]);
        var blocks = new FakeBusyBlockRepository();
        var adapter = StubAdapter.FailingFor(integrationA.Id, new GoogleCalendarBusyBlock(Now.AddDays(1), Now.AddDays(1).AddHours(1)));
        var events = new FakeEventPublisher();

        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            adapter,
            Calls(integrations),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(new FakePractitionerAvailabilityRepository()),
            integrations,
            Tokens(integrations),
            events,
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var synced = await job.RunAsync(Now, CancellationToken.None);

        Assert.Equal(1, synced);
        var block = Assert.Single(blocks.All);
        Assert.Equal(integrationB.Id, block.PractitionerIntegrationId);

        var failed = Assert.Single(events.Failed);
        Assert.Equal(integrationA.Id, failed.IntegrationId);
        var completed = Assert.Single(events.Completed);
        Assert.Equal(integrationB.Id, completed.IntegrationId);

        // #4525 — the failing integration is no longer left silently "Connected" forever: it resolves to
        // Degraded, and the one that synced cleanly resolves back to Connected.
        Assert.Equal(PractitionerIntegrationStatus.Degraded, integrationA.Status);
        Assert.Equal(PractitionerIntegrationStatus.Connected, integrationB.Status);

        // A subsequent tick must not keep hammering a token already known to be failing — Degraded is
        // excluded from GetAllConnectedAsync's set (PreparePractitionerCalendarPullSyncHandler), so only
        // the still-Connected integrationB is attempted again.
        var nextRunSynced = await job.RunAsync(Now.AddMinutes(15), CancellationToken.None);
        Assert.Equal(1, nextRunSynced);
        Assert.Equal(PractitionerIntegrationStatus.Degraded, integrationA.Status);
    }

    // #4486 DoD: an UpdateAvailabilityBlocksCommand failure for one target must not abort the run — the
    // busy blocks it already persisted via Complete stay persisted, and the next target still syncs.
    [Fact]
    public async Task RunAsync_AvailabilityWriteFails_StillPersistsBusyBlocksAndSyncsOtherTargets()
    {
        var actorA = PlatformActorId.New();
        var actorB = PlatformActorId.New();
        var integrationA = Connected(actorA);
        var integrationB = Connected(actorB);
        var integrations = new FakeIntegrationRepository([integrationA, integrationB]);
        var blocks = new FakeBusyBlockRepository();
        var adapter = StubAdapter.Returning(new GoogleCalendarBusyBlock(Now.AddDays(1), Now.AddDays(1).AddHours(1)));
        var events = new FakeEventPublisher();
        var availability = new FailingPractitionerAvailabilityRepository(failFor: actorA);

        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            adapter,
            Calls(integrations),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(availability),
            integrations,
            Tokens(integrations),
            events,
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var synced = await job.RunAsync(Now, CancellationToken.None);

        // Both targets still counted synced — the availability write is a best-effort follow-on to an
        // already-persisted busy-block set, not a precondition of it.
        Assert.Equal(2, synced);
        Assert.Equal(2, blocks.All.Count);
        Assert.Equal(2, events.Completed.Count);
        Assert.Empty(events.Failed);

        Assert.DoesNotContain(availability.Stored, a => a.ActorId == actorA);
        Assert.Contains(availability.Stored, a => a.ActorId == actorB);
    }

    // #4486 regression: a currently in-progress calendar event has a real Start BEFORE `now`
    // (windowStart, since the window is [now, now+30d)) — Google's events.list still returns it. Without
    // clipping to the sync window, PractitionerAvailability.ReplaceRangesInWindow rejects the WHOLE batch
    // (scheduling.availability_range_outside_window) for a target with any such block, silently, on every
    // tick — caught by /code-review before merge.
    [Fact]
    public async Task RunAsync_BusyBlockStartsBeforeNow_IsClippedToTheWindow_NotRejected()
    {
        var actorId = PlatformActorId.New();
        var integration = Connected(actorId);
        var integrations = new FakeIntegrationRepository([integration]);
        var blocks = new FakeBusyBlockRepository();
        // Started 10 minutes ago, ends in 20 — a real in-progress event's unclipped Start/End.
        var adapter = StubAdapter.Returning(new GoogleCalendarBusyBlock(Now.AddMinutes(-10), Now.AddMinutes(20)));
        var availability = new FakePractitionerAvailabilityRepository();

        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            adapter,
            Calls(integrations),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(availability),
            integrations,
            Tokens(integrations),
            new FakeEventPublisher(),
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        await job.RunAsync(Now, CancellationToken.None);

        var stored = await availability.GetByActorAsync(actorId, CancellationToken.None);
        Assert.NotNull(stored);
        var range = Assert.Single(stored!.Ranges);
        // Clipped to windowStart (Now), not the event's real, earlier start.
        Assert.Equal(Now, range.StartUtc);
        Assert.Equal(Now.AddMinutes(20), range.EndUtc);
    }

    // #4486 end-to-end: proves #4480's PractitionerAvailabilityGuard is no longer inert once this wiring
    // lands — a pull-sync-derived busy block now blocks a real ClaimSlotCommand for the overlapping window.
    [Fact]
    public async Task RunAsync_ThenClaimSlotForOverlappingWindow_IsBlockedByPullSyncedAvailability()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var integration = Connected(actorId);
        var integrations = new FakeIntegrationRepository([integration]);
        var blocks = new FakeBusyBlockRepository();
        var busyStart = Now.AddDays(1);
        var busyEnd = busyStart.AddHours(1);
        var adapter = StubAdapter.Returning(new GoogleCalendarBusyBlock(busyStart, busyEnd));
        var availability = new FakePractitionerAvailabilityRepository();

        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            adapter,
            Calls(integrations),
            NoOpConflictsHandler(blocks),
            new UpdateAvailabilityBlocksHandler(availability),
            integrations,
            Tokens(integrations),
            new FakeEventPublisher(),
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        await job.RunAsync(Now, CancellationToken.None);

        var slots = new ClaimableFakeScheduleSlotRepository();
        var slot = ScheduleSlot.CreateHistoricalFixture(tenantId, "Morning Vinyasa", new TimeRange(busyStart, busyEnd), 10, "Yoga", HallId.New());
        slot.OpenBooking();
        await slots.AddAsync(slot, CancellationToken.None);

        var handler = new ClaimSlotHandler(slots, new FakeStudioInstructorRepository([]), availability);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new ClaimSlotCommand(tenantId, slot.Id, actorId, "Olena Kovalenko"), CancellationToken.None));

        Assert.Equal("schedule.practitioner_calendar_unavailable", ex.Message);
        Assert.Null(slot.InstructorId);
    }

    private static ScheduleSlot ASlot(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset start, DateTimeOffset end)
        => ScheduleSlot.Create(tenantId, "Morning Vinyasa", new TimeRange(start, end), 10, "Yoga", HallId.New(), instructorId);

    private static StudioInstructor ALinkedInstructor(TenantId tenantId, PlatformActorId actorId)
    {
        var instructor = StudioInstructor.Create(tenantId, "Teacher");
        instructor.LinkActor(actorId);
        return instructor;
    }

    [Fact]
    public async Task Conflicts_BusyBlockOverlapsSession_SurfacesAConflict()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var instructor = ALinkedInstructor(tenantId, actorId);
        var slot = ASlot(tenantId, instructor.Id, Now.AddDays(1), Now.AddDays(1).AddHours(1));

        var busyBlockRepo = new FakeBusyBlockRepository();
        busyBlockRepo.Seed(PractitionerCalendarBusyBlock.Create(actorId, PractitionerIntegrationId.New(), Now.AddDays(1), Now.AddDays(1).AddMinutes(30), Now));

        var handler = new GetPractitionerCalendarConflictsHandler(
            new GetPractitionerCalendarBusyBlocksHandler(busyBlockRepo),
            new GetTeacherCommitmentsHandler(new FakeStudioInstructorRepository([instructor]), new FakeScheduleSlotRepository(slot)),
            new FakePractitionerAvailabilityRepository());

        var result = await handler.HandleAsync(
            new GetPractitionerCalendarConflictsQuery(actorId, Now, Now.AddDays(2)), CancellationToken.None);

        var conflict = Assert.Single(result);
        Assert.Equal(slot.Id.Value, conflict.SessionId);
        Assert.Equal(tenantId.Value, conflict.TenantId);
    }

    [Fact]
    public async Task Conflicts_BusyBlockDoesNotOverlap_SurfacesNoConflict()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var instructor = ALinkedInstructor(tenantId, actorId);
        var slot = ASlot(tenantId, instructor.Id, Now.AddDays(1), Now.AddDays(1).AddHours(1));

        var busyBlockRepo = new FakeBusyBlockRepository();
        // Busy on a different day entirely.
        busyBlockRepo.Seed(PractitionerCalendarBusyBlock.Create(actorId, PractitionerIntegrationId.New(), Now.AddDays(5), Now.AddDays(5).AddHours(1), Now));

        var handler = new GetPractitionerCalendarConflictsHandler(
            new GetPractitionerCalendarBusyBlocksHandler(busyBlockRepo),
            new GetTeacherCommitmentsHandler(new FakeStudioInstructorRepository([instructor]), new FakeScheduleSlotRepository(slot)),
            new FakePractitionerAvailabilityRepository());

        var result = await handler.HandleAsync(
            new GetPractitionerCalendarConflictsQuery(actorId, Now, Now.AddDays(2)), CancellationToken.None);

        Assert.Empty(result);
    }

    // #4488 — HandleForStudioAsync now composes on PractitionerAvailability (#4479), not the raw
    // busy-block read: cross-tenant isolation (#4435 DoD / epic #4431 AC4) — the SAME actor's
    // platform-wide Unavailable range must never leak which OTHER studio's session it collides with when
    // queried from a different tenant.
    [Fact]
    public async Task Conflicts_ForStudio_OnlyReturnsThatTenants_AndNeverAnotherTenants()
    {
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var actorId = PlatformActorId.New();
        var instructor = ALinkedInstructor(tenantA, actorId);
        var slot = ASlot(tenantA, instructor.Id, Now.AddDays(1), Now.AddDays(1).AddHours(1));

        var availability = new FakePractitionerAvailabilityRepository();
        var unavailable = PractitionerAvailability.Create(actorId);
        unavailable.ReplaceRangesInWindow(
            Now, Now.AddDays(2), [new TimeRange(Now.AddDays(1), Now.AddDays(1).AddMinutes(30))], Now);
        availability.Add(unavailable);

        var handler = new GetPractitionerCalendarConflictsHandler(
            new GetPractitionerCalendarBusyBlocksHandler(new FakeBusyBlockRepository()),
            new GetTeacherCommitmentsHandler(new FakeStudioInstructorRepository([instructor]), new FakeScheduleSlotRepository(slot)),
            availability);

        var query = new GetPractitionerCalendarConflictsQuery(actorId, Now, Now.AddDays(2));

        var forA = await handler.HandleForStudioAsync(query, tenantA, CancellationToken.None);
        var forB = await handler.HandleForStudioAsync(query, tenantB, CancellationToken.None);

        Assert.Single(forA);
        Assert.Empty(forB);
    }

    // #4488 DoD: proves the reconciliation actually changed behavior — HandleForStudioAsync now finds a
    // conflict PractitionerAvailability records even though the raw busy-block read (what it used to
    // compose on) has nothing for this actor at all, e.g. because a pull-sync run already superseded the
    // busy-block row for this window while its availability write landed.
    [Fact]
    public async Task Conflicts_ForStudio_FindsConflictFromAvailability_EvenWhenNoRawBusyBlockExists()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var instructor = ALinkedInstructor(tenantId, actorId);
        var slot = ASlot(tenantId, instructor.Id, Now.AddDays(1), Now.AddDays(1).AddHours(1));

        var availability = new FakePractitionerAvailabilityRepository();
        var unavailable = PractitionerAvailability.Create(actorId);
        unavailable.ReplaceRangesInWindow(
            Now, Now.AddDays(2), [new TimeRange(Now.AddDays(1), Now.AddDays(1).AddMinutes(30))], Now);
        availability.Add(unavailable);

        // Deliberately empty — the old busy-block-based composition would have found nothing here.
        var busyBlockRepo = new FakeBusyBlockRepository();

        var handler = new GetPractitionerCalendarConflictsHandler(
            new GetPractitionerCalendarBusyBlocksHandler(busyBlockRepo),
            new GetTeacherCommitmentsHandler(new FakeStudioInstructorRepository([instructor]), new FakeScheduleSlotRepository(slot)),
            availability);

        var forStudio = await handler.HandleForStudioAsync(
            new GetPractitionerCalendarConflictsQuery(actorId, Now, Now.AddDays(2)), tenantId, CancellationToken.None);
        var forPractitioner = await handler.HandleAsync(
            new GetPractitionerCalendarConflictsQuery(actorId, Now, Now.AddDays(2)), CancellationToken.None);

        Assert.Single(forStudio);
        // The practitioner's own view intentionally stays on the raw busy-block read (owner decision,
        // partial compose) — it does NOT pick up the availability-only range.
        Assert.Empty(forPractitioner);
    }

    // Structural enforcement (mirrors PractitionerCalendarBusyBlockTests.CarriesNoCalendarContentFields):
    // the studio-admin-facing DTO must never carry a personal-event content or reason field, so a later
    // well-intentioned "just add the reason for the UI" change fails a test instead of shipping.
    [Fact]
    public void StudioCalendarConflictDto_CarriesNoPersonalEventContentOrReasonFields()
    {
        var forbiddenNameFragments = new[] { "title", "description", "attendee", "location", "subject", "summary", "notes", "reason" };

        var members = typeof(StudioCalendarConflictDto)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(p => p.Name);

        var violations = members
            .Where(name => forbiddenNameFragments.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.True(violations.Count == 0,
            "StudioCalendarConflictDto must carry no personal-event content or reason fields: " + string.Join(", ", violations));
    }

    private sealed class FakeEventPublisher : IPractitionerCalendarSyncEventPublisher
    {
        public List<PractitionerCalendarSyncCompleted> Completed { get; } = [];
        public List<PractitionerCalendarSyncFailed> Failed { get; } = [];

        public Task PublishAsync(PractitionerCalendarSyncCompleted syncCompleted, CancellationToken cancellationToken)
        {
            Completed.Add(syncCompleted);
            return Task.CompletedTask;
        }

        public Task PublishAsync(PractitionerCalendarSyncFailed syncFailed, CancellationToken cancellationToken)
        {
            Failed.Add(syncFailed);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeIntegrationRepository(IReadOnlyList<PractitionerIntegration> seeded) : IPractitionerIntegrationRepository
    {
        public Task<PractitionerIntegration?> FindAsync(PlatformActorId actorId, PractitionerIntegrationProvider provider, CancellationToken ct)
            => Task.FromResult(seeded.FirstOrDefault(i => i.ActorId == actorId && i.Provider == provider));
        public Task<IReadOnlyList<PractitionerIntegration>> GetByActorAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerIntegration>> GetAllConnectedAsync(PractitionerIntegrationProvider provider, CancellationToken ct)
            => Task.FromResult((IReadOnlyList<PractitionerIntegration>)seeded.Where(i => i.Provider == provider && i.Status == PractitionerIntegrationStatus.Connected).ToList());
        public Task<PractitionerIntegration?> FindByIdAsync(PractitionerIntegrationId id, CancellationToken ct)
            => Task.FromResult(seeded.FirstOrDefault(i => i.Id == id));
        public Task AddAsync(PractitionerIntegration integration, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteCalendarDataAsync(PractitionerIntegrationId practitionerIntegrationId, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    // #4486/#4488 — a real (not throwing) fake so HandleForStudioAsync's PractitionerAvailability
    // composition and the pull-sync job's UpdateAvailabilityBlocksHandler call both round-trip.
    private sealed class FakePractitionerAvailabilityRepository : IPractitionerAvailabilityRepository
    {
        private readonly List<PractitionerAvailability> _store = [];

        public Task<PractitionerAvailability?> GetByActorAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult(_store.FirstOrDefault(a => a.ActorId == actorId));

        public void Add(PractitionerAvailability availability) => _store.Add(availability);

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeBusyBlockRepository : IPractitionerCalendarBusyBlockRepository
    {
        private readonly List<PractitionerCalendarBusyBlock> _store = [];
        public IReadOnlyList<PractitionerCalendarBusyBlock> All => _store;
        public void Seed(PractitionerCalendarBusyBlock block) => _store.Add(block);

        public Task<IReadOnlyList<PractitionerCalendarBusyBlock>> GetByActorAndWindowAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult((IReadOnlyList<PractitionerCalendarBusyBlock>)_store.Where(b => b.ActorId == actorId && b.StartUtc < to && from < b.EndUtc).ToList());

        public Task ReplaceWindowAsync(PractitionerIntegrationId practitionerIntegrationId, DateTimeOffset windowStart, DateTimeOffset windowEnd, IReadOnlyList<PractitionerCalendarBusyBlock> fresh, CancellationToken ct)
        {
            _store.RemoveAll(b => b.PractitionerIntegrationId == practitionerIntegrationId && b.StartUtc >= windowStart && b.EndUtc <= windowEnd);
            _store.AddRange(fresh);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    // #4486 — fails GetByActorAsync for one designated actor, to prove that failure does not abort the
    // pull-sync run for other targets or lose the busy blocks Complete already persisted.
    private sealed class FailingPractitionerAvailabilityRepository(PlatformActorId failFor) : IPractitionerAvailabilityRepository
    {
        private readonly List<PractitionerAvailability> _store = [];

        // Exposed for assertion without going through GetByActorAsync, which deliberately throws for
        // `failFor` — the point under test.
        public IReadOnlyList<PractitionerAvailability> Stored => _store;

        public Task<PractitionerAvailability?> GetByActorAsync(PlatformActorId actorId, CancellationToken ct)
        {
            if (actorId == failFor)
                throw new InvalidOperationException("scheduling.availability_write_failed");

            return Task.FromResult(_store.FirstOrDefault(a => a.ActorId == actorId));
        }

        public void Add(PractitionerAvailability availability) => _store.Add(availability);

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    // #4486 — a writable slot repository (FindAsync + SaveChangesAsync) for the end-to-end
    // pull-sync-then-claim test; the read-only FakeScheduleSlotRepository below only ever supports the
    // conflicts-query path.
    private sealed class ClaimableFakeScheduleSlotRepository : IScheduleSlotRepository
    {
        private readonly Dictionary<ScheduleSlotId, ScheduleSlot> _store = [];

        public Task RemoveAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(ScheduleSlot slot, CancellationToken ct)
        {
            _store[slot.Id] = slot;
            return Task.CompletedTask;
        }

        public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(_store.TryGetValue(id, out var slot) && slot.TenantId == tenantId ? slot : null);

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

        public Task<bool> ExistsForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<InstructorLedSummary>> GetFutureLedSummaryAsync(TenantId tenantId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetPublishedForFeedByTenantIdsAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlySet<TenantId>> ListTenantIdsWithBookingOpenSlotAsync(IReadOnlyCollection<TenantId> candidateTenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetOwnedOrLedInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountOnlineByOwnerAsync(SlotOwner owner, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct, ScheduleSlotId? excludeSlotId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> ListHostingRequestDraftsAsync(PlatformActorId ownerActorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetOverlappingAsync(TenantId tenantId, DateTimeOffset startUtc, DateTimeOffset endUtc, HallId? hallId, StudioInstructorId? instructorId, ScheduleSlotId? excludeSlotId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeScheduleSlotRepository(ScheduleSlot seeded) : IScheduleSlotRepository
    {
        public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ExistsForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<InstructorLedSummary>> GetFutureLedSummaryAsync(TenantId tenantId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetPublishedForFeedByTenantIdsAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlySet<TenantId>> ListTenantIdsWithBookingOpenSlotAsync(IReadOnlyCollection<TenantId> candidateTenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        // #6520 — GetTeacherCommitmentsHandler now reads through the owned-or-led union (#6294); this
        // fake seeds no practitioner-owned (venue-less) slot, so it mirrors GetByInstructorIdsAndDateRangeAsync's
        // led-only match rather than throwing.
        public Task<IReadOnlyList<ScheduleSlot>> GetOwnedOrLedInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult((IReadOnlyList<ScheduleSlot>)(
                (seeded.Owner.Kind == SlotOwnerKind.Practitioner && seeded.Owner.Id == actorId.Value)
                || (seeded.InstructorId.HasValue && instructorIds.Contains(seeded.InstructorId.Value))
                    ? seeded.Status != ScheduleSlotStatus.Cancelled ? [seeded] : []
                    : []));
        public Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult((IReadOnlyList<ScheduleSlot>)(seeded.InstructorId.HasValue && instructorIds.Contains(seeded.InstructorId.Value) && seeded.Status != ScheduleSlotStatus.Cancelled ? [seeded] : []));
        public Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountOnlineByOwnerAsync(SlotOwner owner, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct, ScheduleSlotId? excludeSlotId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> ListHostingRequestDraftsAsync(PlatformActorId ownerActorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetOverlappingAsync(TenantId tenantId, DateTimeOffset startUtc, DateTimeOffset endUtc, HallId? hallId, StudioInstructorId? instructorId, ScheduleSlotId? excludeSlotId, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeStudioInstructorRepository(IReadOnlyList<StudioInstructor> seeded) : IStudioInstructorRepository
    {
        public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct)
            => Task.FromResult((IReadOnlyList<StudioInstructor>)seeded.Where(i => i.LinkedActorId.HasValue && actorIds.Contains(i.LinkedActorId.Value)).ToList());
        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    // A FAKE, not a mock — no live Google call is ever reachable from this test.
    private sealed class StubAdapter : IGoogleCalendarAdapter
    {
        private readonly IReadOnlyList<GoogleCalendarBusyBlock> _blocks;
        private readonly PractitionerIntegrationId? _failFor;
        private readonly int _unauthorizedCalls;
        private readonly bool _networkFailureAfterUnauthorized;
        private int _callCount;

        private StubAdapter(
            IReadOnlyList<GoogleCalendarBusyBlock> blocks, PractitionerIntegrationId? failFor, int unauthorizedCalls = 0,
            bool networkFailureAfterUnauthorized = false)
        {
            _blocks = blocks;
            _failFor = failFor;
            _unauthorizedCalls = unauthorizedCalls;
            _networkFailureAfterUnauthorized = networkFailureAfterUnauthorized;
        }

        public int CallCount => _callCount;

        // #4570 — answers 401 for the first <paramref name="calls"/> calls and succeeds afterwards, which
        // is what lets one test express 401-then-success and another 401-then-401 against the same stub.
        public static StubAdapter Unauthorized(int calls, params GoogleCalendarBusyBlock[] blocks) => new(blocks, null, calls);

        // #4570 — 401 first, then a transport fault on the RETRY: the one path where the credential has
        // already been rotated and saved (so Syncing is committed) and the second call still does not
        // return. See the job's own catch for why that must not be allowed to escape.
        public static StubAdapter UnauthorizedThenNetworkFailure() => new([], null, 1, networkFailureAfterUnauthorized: true);

        public static StubAdapter Returning(params GoogleCalendarBusyBlock[] blocks) => new(blocks, null);

        // Fails for the FIRST call only when it targets the given integration's access token is not
        // knowable here (the adapter only ever sees a token) — so instead this fails the Nth call, which
        // the test arranges to be the targeted integration's call order.
        public static StubAdapter FailingFor(PractitionerIntegrationId integrationId, params GoogleCalendarBusyBlock[] blocks) => new(blocks, integrationId);

        public Task<string> InsertEventAsync(string accessToken, string calendarId, GoogleCalendarEventPayload payload, CancellationToken ct, bool tagAsFlowOsOwned = false)
            => throw new NotSupportedException();
        public Task UpdateEventAsync(string accessToken, string calendarId, string eventId, GoogleCalendarEventPayload payload, CancellationToken ct, bool tagAsFlowOsOwned = false)
            => throw new NotSupportedException();
        public Task DeleteEventAsync(string accessToken, string calendarId, string eventId, CancellationToken ct) => throw new NotSupportedException();
        public Task PingAsync(string accessToken, string calendarId, CancellationToken ct) => throw new NotSupportedException();
        public Task<string> CreateCalendarAsync(string accessToken, string summary, CancellationToken ct) => throw new NotSupportedException();

        // G3 (#10257): a connection made with calendar.freebusy asks free/busy instead of listing events — the
        // answer has the same shape (start/end only), so the stub serves both from one configuration.
        public Task<IReadOnlyList<GoogleCalendarBusyBlock>> QueryFreeBusyAsync(
            string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken ct)
            => ListBusyBlocksAsync(accessToken, calendarId, windowStartUtc, windowEndUtc, ct);

        public Task<IReadOnlyList<GoogleCalendarBusyBlock>> ListBusyBlocksAsync(
            string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken ct)
        {
            _callCount++;
            if (_callCount <= _unauthorizedCalls)
                throw new GoogleCalendarApiException(401, "{\"error\":\"invalid_credentials\"}");

            if (_networkFailureAfterUnauthorized)
                throw new HttpRequestException("connection reset");

            if (_failFor is not null && _callCount == 1)
                throw new InvalidOperationException("google.list_busy_blocks_rejected");

            return Task.FromResult(_blocks);
        }
    }


    // #4562 — the credential read paths now resolve through PractitionerGoogleAccessTokens. The OAuth
    // client here has no refresh behaviour configured and THROWS if a refresh is attempted, so a test
    // covering a live (non-expired) token fails loudly if the resolver ever refreshes unconditionally.
    private static PractitionerGoogleAccessTokens Tokens(IPractitionerIntegrationRepository integrations)
        => new(new StubEncryption(), new NoRefreshGoogleOAuthClient(), integrations,
            NullLogger<PractitionerGoogleAccessTokens>.Instance);

    // #4570 — the one-refresh-one-retry wrapper the job now calls Google through. Built on the same
    // NoRefreshGoogleOAuthClient as Tokens above, so any test that does NOT expect a refresh fails loudly
    // if one happens; the 401 tests below pass their own refreshing client instead.
    private static PractitionerGoogleCalendarCall Calls(IPractitionerIntegrationRepository integrations)
        => Calls(integrations, Tokens(integrations));

    private static PractitionerGoogleCalendarCall Calls(
        IPractitionerIntegrationRepository integrations, PractitionerGoogleAccessTokens tokens)
        => new(integrations, tokens, NullLogger<PractitionerGoogleCalendarCall>.Instance);

    private static PractitionerGoogleAccessTokens RefreshingTokens(
        IPractitionerIntegrationRepository integrations, CountingGoogleOAuthClient oauth)
        => new(new StubEncryption(), oauth, integrations, NullLogger<PractitionerGoogleAccessTokens>.Instance);


    // #4570 — a client that DOES refresh, and counts how often. "Exactly one refresh" is the property the
    // 401 tests are really asserting; a counter is the only way to tell one refresh from a retry loop
    // that happens to stop when the adapter runs out of failures.
    private sealed class CountingGoogleOAuthClient : IGoogleOAuthClient
    {
        private readonly bool _refusesRefresh;

        public CountingGoogleOAuthClient(bool refusesRefresh = false) => _refusesRefresh = refusesRefresh;

        public int RefreshCalls { get; private set; }

        public Task<GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
        {
            RefreshCalls++;
            return _refusesRefresh
                ? throw new InvalidOperationException("practitioner_integration.google_refresh_rejected")
                : Task.FromResult(new GoogleOAuthTokenResult("refreshed-access-token", null, 3600));
        }

        public Task RevokeAsync(string token, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class NoRefreshGoogleOAuthClient : IGoogleOAuthClient
    {
        public Task<GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
            => throw new NotSupportedException("A refresh was attempted where the test expected a live token.");

        public Task RevokeAsync(string token, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubEncryption : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, PlatformActorId actorId) => $"enc:{plaintext}";
        public string Decrypt(string ciphertext, PlatformActorId actorId) => ciphertext.StartsWith("enc:", StringComparison.Ordinal) ? ciphertext[4..] : ciphertext;
    }
}
