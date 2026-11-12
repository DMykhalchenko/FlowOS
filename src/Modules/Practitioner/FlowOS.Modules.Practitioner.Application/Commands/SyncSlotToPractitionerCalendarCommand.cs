// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4434) — push
// sync onto a practitioner's personal Google Calendar, driven by Scheduling's SlotInstructorAssigned and
// ClassCancelled outbox events. Split into Prepare/Complete pairs, unlike TenantCalendarSyncRecord's one
// self-contained handler (#4426/#4427/#4429): the actual Google API call goes through
// IGoogleCalendarAdapter, which belongs to the Integrations module — Practitioner must not reference it
// (module-boundary rule, AGENTS.md). The Web-layer IOutboxEventHandler is the only place that legitimately
// composes both modules: it calls Prepare here, then the adapter directly, then Complete with the outcome.
// The decrypted access token exists only for the duration of that one Web-layer call — it is never stored,
// logged, or returned from anywhere but Prepare.
public sealed record PreparePractitionerCalendarSyncCommand(PlatformActorId ActorId, TenantId? TenantId, Guid SessionId);

// Null from the handler below means "no-op, do not call the adapter" — see the handler's own remarks for
// the three cases that produce it.
public sealed record PractitionerCalendarSyncPreparation(
    PractitionerIntegrationId IntegrationId, string AccessToken, bool UsesAppCalendar = false, string? FlowOsCalendarId = null);

public sealed class PreparePractitionerCalendarSyncHandler
{
    private readonly IPractitionerIntegrationRepository _integrations;
    private readonly IPractitionerCalendarSyncRecordRepository _records;
    private readonly PractitionerGoogleAccessTokens _tokens;
    private readonly ILogger<PreparePractitionerCalendarSyncHandler> _logger;

    public PreparePractitionerCalendarSyncHandler(
        IPractitionerIntegrationRepository integrations,
        IPractitionerCalendarSyncRecordRepository records,
        PractitionerGoogleAccessTokens tokens,
        ILogger<PreparePractitionerCalendarSyncHandler> logger)
    {
        _integrations = integrations;
        _records = records;
        _tokens = tokens;
        _logger = logger;
    }

    public async Task<PractitionerCalendarSyncPreparation?> HandleAsync(
        PreparePractitionerCalendarSyncCommand command, CancellationToken cancellationToken)
    {
        var integration = await _integrations
            .FindAsync(command.ActorId, PractitionerIntegrationProvider.GoogleCalendar, cancellationToken)
            .ConfigureAwait(false);

        // No-op, not an error: an instructor with no linked platform identity, or a linked one who has
        // never connected (or has since disconnected) their Google Calendar, is an expected, common
        // state — not a defect (per the issue's own DoD).
        if (integration is not { Status: PractitionerIntegrationStatus.Connected or PractitionerIntegrationStatus.Degraded } || integration.Credential is not { } credential)
            return null;

        var existing = await _records
            .FindAsync(integration.Id, command.TenantId, command.SessionId, cancellationToken)
            .ConfigureAwait(false);

        // Idempotent on redelivery (IOutboxEventHandler's at-least-once contract): a record already
        // Synced for this session means an earlier delivery already succeeded.
        if (existing is { State: CalendarSyncState.Synced })
            return null;

        // #4562 — refreshes the token first when it has expired, so a push triggered hours after the
        // connect does not hand the adapter a dead credential. Both non-Available outcomes return null
        // here, which is this handler's existing "no-op, do not call the adapter" contract: unlike the
        // pull job, this path is driven by one outbox event and has no lifecycle of its own to drive. The
        // 15-minute pull sweep is what records Degraded, off the same refusal.
        var token = await _tokens.ResolveAsync(integration, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
        if (token.Outcome != GoogleAccessTokenOutcome.Available)
        {
            _logger.LogWarning(
                "No usable Google access token for actor {ActorId} ({Outcome}) — skipping calendar sync.",
                command.ActorId.Value, token.Outcome);
            return null;
        }

        return new PractitionerCalendarSyncPreparation(integration.Id, token.AccessToken!, integration.UsesAppCalendar, integration.FlowOsCalendarId);
    }
}

public sealed record CompletePractitionerCalendarSyncCommand(
    TenantId? TenantId, PractitionerIntegrationId IntegrationId, Guid SessionId, string? GoogleEventId, string? Error, string? GoogleCalendarId = null);

public sealed class CompletePractitionerCalendarSyncHandler
{
    private readonly IPractitionerCalendarSyncRecordRepository _records;

    public CompletePractitionerCalendarSyncHandler(IPractitionerCalendarSyncRecordRepository records) => _records = records;

    public async Task HandleAsync(CompletePractitionerCalendarSyncCommand command, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var existing = await _records
            .FindAsync(command.IntegrationId, command.TenantId, command.SessionId, cancellationToken)
            .ConfigureAwait(false);

        var record = existing ?? PractitionerCalendarSyncRecord.Create(command.TenantId, command.IntegrationId, command.SessionId, now);

        if (command.GoogleEventId is { } googleEventId)
            record.MarkSynced(googleEventId, now, command.GoogleCalendarId);
        else
            record.MarkFailed(command.Error ?? "unknown_error", now);

        if (existing is null)
            await _records.AddAsync(record, cancellationToken).ConfigureAwait(false);

        await _records.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

// ClassCancelled carries no instructor/actor info (see Scheduling.Domain.Events.ClassCancelled), so unlike
// insert, delete never resolves a PlatformActorId — it looks the existing record up by (TenantId,
// SessionId) alone and, when nothing further needs Google's API, finishes the whole job itself.
public sealed record PreparePractitionerCalendarDeleteCommand(TenantId? TenantId, Guid SessionId);

public sealed record PractitionerCalendarDeletePreparation(PractitionerIntegrationId IntegrationId, string GoogleEventId, string AccessToken, string? GoogleCalendarId = null);

public sealed class PreparePractitionerCalendarDeleteHandler
{
    private readonly IPractitionerCalendarSyncRecordRepository _records;
    private readonly IPractitionerIntegrationRepository _integrations;
    private readonly PractitionerGoogleAccessTokens _tokens;
    private readonly ILogger<PreparePractitionerCalendarDeleteHandler> _logger;

    public PreparePractitionerCalendarDeleteHandler(
        IPractitionerCalendarSyncRecordRepository records,
        IPractitionerIntegrationRepository integrations,
        PractitionerGoogleAccessTokens tokens,
        ILogger<PreparePractitionerCalendarDeleteHandler> logger)
    {
        _records = records;
        _integrations = integrations;
        _tokens = tokens;
        _logger = logger;
    }

    // Returns null whenever there is nothing further for the caller to do — either no record ever
    // existed for this session, a prior delivery already finished the job (idempotent on redelivery), or
    // this call itself finished the job (no Google event was ever created for this session, so there is
    // nothing to delete against Google — MarkDeleted, save, done).
    public async Task<PractitionerCalendarDeletePreparation?> HandleAsync(
        PreparePractitionerCalendarDeleteCommand command, CancellationToken cancellationToken)
    {
        var record = await _records
            .FindByTenantAndSessionAsync(command.TenantId, command.SessionId, cancellationToken)
            .ConfigureAwait(false);

        if (record is null or { State: CalendarSyncState.Deleted })
            return null;

        if (record.GoogleEventId is not { } googleEventId)
        {
            record.MarkDeleted(DateTimeOffset.UtcNow);
            await _records.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }

        var integration = await _integrations.FindByIdAsync(record.PractitionerIntegrationId, cancellationToken).ConfigureAwait(false);
        if (integration?.Credential is not { } credential)
        {
            // Defensive: the integration this record points at should always exist while the record does
            // (RevokePractitionerIntegrationCommand deletes calendar-sync rows before it revokes) — but a
            // caller must never assume that stays true forever, so this bookkeeps the anomaly instead of
            // throwing back into the outbox drain.
            record.MarkFailed("practitioner_calendar_sync.integration_missing", DateTimeOffset.UtcNow);
            await _records.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }

        var token = await _tokens.ResolveAsync(integration, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
        if (token.Outcome != GoogleAccessTokenOutcome.Available)
        {
            _logger.LogWarning(
                "No usable Google access token for integration {IntegrationId} ({Outcome}) — skipping calendar delete.",
                integration.Id.Value, token.Outcome);
            record.MarkFailed("practitioner_calendar_sync.credential_unreadable", DateTimeOffset.UtcNow);
            await _records.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }

        return new PractitionerCalendarDeletePreparation(record.PractitionerIntegrationId, googleEventId, token.AccessToken!, record.GoogleCalendarId);
    }
}

public sealed record CompletePractitionerCalendarDeleteCommand(TenantId? TenantId, Guid SessionId, bool Success, string? Error);

public sealed class CompletePractitionerCalendarDeleteHandler
{
    private readonly IPractitionerCalendarSyncRecordRepository _records;

    public CompletePractitionerCalendarDeleteHandler(IPractitionerCalendarSyncRecordRepository records) => _records = records;

    public async Task HandleAsync(CompletePractitionerCalendarDeleteCommand command, CancellationToken cancellationToken)
    {
        var record = await _records
            .FindByTenantAndSessionAsync(command.TenantId, command.SessionId, cancellationToken)
            .ConfigureAwait(false);

        if (record is null)
            return;

        var now = DateTimeOffset.UtcNow;
        if (command.Success)
            record.MarkDeleted(now);
        else
            record.MarkFailed(command.Error ?? "unknown_error", now);

        await _records.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

// The minimal `(string? AccessToken)` read shape that used to live here is gone (#4562). It was the
// mechanism of the bug rather than an innocent simplification: reading ONLY the access token is what made
// RefreshToken and ExpiresAtUtc write-only fields, so a credential's expiry was structurally unreadable
// from every path that used it. PractitionerGoogleAccessTokens now owns the whole payload.

// G3 (#10257) — remembers the secondary calendar «FlowOS» once it exists on the person's account.
public sealed record SetPractitionerFlowOsCalendarCommand(PractitionerIntegrationId IntegrationId, string CalendarId);

public sealed class SetPractitionerFlowOsCalendarHandler
{
    private readonly IPractitionerIntegrationRepository _integrations;

    public SetPractitionerFlowOsCalendarHandler(IPractitionerIntegrationRepository integrations) => _integrations = integrations;

    public async Task HandleAsync(SetPractitionerFlowOsCalendarCommand command, CancellationToken cancellationToken)
    {
        var integration = await _integrations.FindByIdAsync(command.IntegrationId, cancellationToken).ConfigureAwait(false);
        if (integration is null)
            return;

        integration.SetFlowOsCalendar(command.CalendarId);
        await _integrations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
