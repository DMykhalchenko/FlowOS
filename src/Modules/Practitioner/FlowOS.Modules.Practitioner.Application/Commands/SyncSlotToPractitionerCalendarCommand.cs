// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Security;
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
public sealed record PreparePractitionerCalendarSyncCommand(PlatformActorId ActorId, TenantId TenantId, Guid SessionId);

// Null from the handler below means "no-op, do not call the adapter" — see the handler's own remarks for
// the three cases that produce it.
public sealed record PractitionerCalendarSyncPreparation(PractitionerIntegrationId IntegrationId, string AccessToken);

public sealed class PreparePractitionerCalendarSyncHandler
{
    private readonly IPractitionerIntegrationRepository _integrations;
    private readonly IPractitionerCalendarSyncRecordRepository _records;
    private readonly ICredentialEncryptionService _encryption;
    private readonly ILogger<PreparePractitionerCalendarSyncHandler> _logger;

    public PreparePractitionerCalendarSyncHandler(
        IPractitionerIntegrationRepository integrations,
        IPractitionerCalendarSyncRecordRepository records,
        ICredentialEncryptionService encryption,
        ILogger<PreparePractitionerCalendarSyncHandler> logger)
    {
        _integrations = integrations;
        _records = records;
        _encryption = encryption;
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

        string accessToken;
        try
        {
            var plaintext = _encryption.Decrypt(credential.EncryptedValue, command.ActorId);
            var payload = JsonSerializer.Deserialize<PractitionerCalendarCredentialPayload>(plaintext);
            if (string.IsNullOrWhiteSpace(payload?.AccessToken))
                return null;

            accessToken = payload.AccessToken;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            _logger.LogWarning(ex, "Stored credential for actor {ActorId} could not be read — skipping calendar sync.", command.ActorId.Value);
            return null;
        }

        return new PractitionerCalendarSyncPreparation(integration.Id, accessToken);
    }
}

public sealed record CompletePractitionerCalendarSyncCommand(
    TenantId TenantId, PractitionerIntegrationId IntegrationId, Guid SessionId, string? GoogleEventId, string? Error);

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
            record.MarkSynced(googleEventId, now);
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
public sealed record PreparePractitionerCalendarDeleteCommand(TenantId TenantId, Guid SessionId);

public sealed record PractitionerCalendarDeletePreparation(PractitionerIntegrationId IntegrationId, string GoogleEventId, string AccessToken);

public sealed class PreparePractitionerCalendarDeleteHandler
{
    private readonly IPractitionerCalendarSyncRecordRepository _records;
    private readonly IPractitionerIntegrationRepository _integrations;
    private readonly ICredentialEncryptionService _encryption;
    private readonly ILogger<PreparePractitionerCalendarDeleteHandler> _logger;

    public PreparePractitionerCalendarDeleteHandler(
        IPractitionerCalendarSyncRecordRepository records,
        IPractitionerIntegrationRepository integrations,
        ICredentialEncryptionService encryption,
        ILogger<PreparePractitionerCalendarDeleteHandler> logger)
    {
        _records = records;
        _integrations = integrations;
        _encryption = encryption;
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

        try
        {
            var plaintext = _encryption.Decrypt(credential.EncryptedValue, integration.ActorId);
            var payload = JsonSerializer.Deserialize<PractitionerCalendarCredentialPayload>(plaintext);
            if (string.IsNullOrWhiteSpace(payload?.AccessToken))
            {
                record.MarkFailed("practitioner_calendar_sync.credential_unreadable", DateTimeOffset.UtcNow);
                await _records.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return null;
            }

            return new PractitionerCalendarDeletePreparation(record.PractitionerIntegrationId, googleEventId, payload.AccessToken);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            _logger.LogWarning(ex, "Stored credential for integration {IntegrationId} could not be read — skipping calendar delete.", integration.Id.Value);
            record.MarkFailed("practitioner_calendar_sync.credential_unreadable", DateTimeOffset.UtcNow);
            await _records.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
    }
}

public sealed record CompletePractitionerCalendarDeleteCommand(TenantId TenantId, Guid SessionId, bool Success, string? Error);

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

// Reads only the field this module needs off the same wire shape HandlePractitionerOAuthCallbackHandler
// writes (PractitionerGoogleCredentialPayload) — kept as its own minimal record here rather than a shared
// reference, matching RevokePractitionerIntegrationCommand's RevocablePayload precedent: the coupling
// between these handlers is "same JSON", not a type either should own on the other's behalf.
internal sealed record PractitionerCalendarCredentialPayload(string? AccessToken);
