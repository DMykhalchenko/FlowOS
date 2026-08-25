// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Security;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4435) — pull
// sync: periodically read the practitioner's personal Google Calendar for busy blocks (Pattern B). Split
// into Prepare/Complete for the same reason as push sync (SyncSlotToPractitionerCalendarCommand,
// #4434): the actual Google API call goes through IGoogleCalendarAdapter, which belongs to the
// Integrations module — Practitioner must not reference it. The Web-layer periodic job calls Prepare to
// get every Connected integration + its decrypted access token, calls the adapter once per integration,
// then calls Complete to persist the fresh busy-block set.
public sealed record PreparePractitionerCalendarPullSyncCommand;

public sealed record PractitionerCalendarPullSyncTarget(PractitionerIntegrationId IntegrationId, PlatformActorId ActorId, string AccessToken);

public sealed class PreparePractitionerCalendarPullSyncHandler
{
    private readonly IPractitionerIntegrationRepository _integrations;
    private readonly ICredentialEncryptionService _encryption;
    private readonly ILogger<PreparePractitionerCalendarPullSyncHandler> _logger;

    public PreparePractitionerCalendarPullSyncHandler(
        IPractitionerIntegrationRepository integrations, ICredentialEncryptionService encryption,
        ILogger<PreparePractitionerCalendarPullSyncHandler> logger)
    {
        _integrations = integrations;
        _encryption = encryption;
        _logger = logger;
    }

    public async Task<IReadOnlyList<PractitionerCalendarPullSyncTarget>> HandleAsync(
        PreparePractitionerCalendarPullSyncCommand command, CancellationToken cancellationToken)
    {
        var connected = await _integrations
            .GetAllConnectedAsync(PractitionerIntegrationProvider.GoogleCalendar, cancellationToken)
            .ConfigureAwait(false);

        var targets = new List<PractitionerCalendarPullSyncTarget>(connected.Count);
        foreach (var integration in connected)
        {
            if (integration.Credential is not { } credential)
                continue;

            try
            {
                var plaintext = _encryption.Decrypt(credential.EncryptedValue, integration.ActorId);
                var payload = JsonSerializer.Deserialize<PractitionerCalendarCredentialPayload>(plaintext);
                if (string.IsNullOrWhiteSpace(payload?.AccessToken))
                    continue;

                targets.Add(new PractitionerCalendarPullSyncTarget(integration.Id, integration.ActorId, payload.AccessToken));
            }
            catch (Exception ex) when (ex is CryptographicException or JsonException)
            {
                _logger.LogWarning(
                    ex, "Stored credential for integration {IntegrationId} could not be read — skipping this pull-sync run.", integration.Id.Value);
            }
        }

        return targets;
    }
}

public sealed record PractitionerCalendarBusyRange(DateTimeOffset Start, DateTimeOffset End);

public sealed record CompletePractitionerCalendarPullSyncCommand(
    PractitionerIntegrationId IntegrationId, PlatformActorId ActorId,
    DateTimeOffset WindowStartUtc, DateTimeOffset WindowEndUtc,
    IReadOnlyList<PractitionerCalendarBusyRange> BusyBlocks);

public sealed class CompletePractitionerCalendarPullSyncHandler
{
    private readonly IPractitionerCalendarBusyBlockRepository _blocks;

    public CompletePractitionerCalendarPullSyncHandler(IPractitionerCalendarBusyBlockRepository blocks) => _blocks = blocks;

    public async Task HandleAsync(CompletePractitionerCalendarPullSyncCommand command, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var fresh = command.BusyBlocks
            .Select(b => PractitionerCalendarBusyBlock.Create(command.ActorId, command.IntegrationId, b.Start, b.End, now))
            .ToList();

        await _blocks
            .ReplaceWindowAsync(command.IntegrationId, command.WindowStartUtc, command.WindowEndUtc, fresh, cancellationToken)
            .ConfigureAwait(false);
        await _blocks.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

// Reads only the field this handler needs off the same wire shape HandlePractitionerOAuthCallbackHandler
// writes (PractitionerGoogleCredentialPayload) — kept as its own minimal record here rather than a shared
// reference, matching RevokePractitionerIntegrationCommand's RevocablePayload precedent: the coupling
// between these handlers is "same JSON", not a type either should own on the other's behalf.
internal sealed record PractitionerCalendarCredentialPayload(string? AccessToken);
