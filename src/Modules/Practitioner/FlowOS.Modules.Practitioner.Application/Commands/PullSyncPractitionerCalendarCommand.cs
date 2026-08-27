// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Application.Queries;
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
public sealed record PreparePractitionerCalendarPullSyncCommand(DateTimeOffset NowUtc);

public sealed record PractitionerCalendarPullSyncTarget(PractitionerIntegrationId IntegrationId, PlatformActorId ActorId, string AccessToken);

public sealed class PreparePractitionerCalendarPullSyncHandler
{
    private readonly IPractitionerIntegrationRepository _integrations;
    private readonly PractitionerGoogleAccessTokens _tokens;
    private readonly ILogger<PreparePractitionerCalendarPullSyncHandler> _logger;

    public PreparePractitionerCalendarPullSyncHandler(
        IPractitionerIntegrationRepository integrations, PractitionerGoogleAccessTokens tokens,
        ILogger<PreparePractitionerCalendarPullSyncHandler> logger)
    {
        _integrations = integrations;
        _tokens = tokens;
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
            var token = await _tokens.ResolveAsync(integration, command.NowUtc, cancellationToken).ConfigureAwait(false);

            switch (token.Outcome)
            {
                case GoogleAccessTokenOutcome.Available:
                    targets.Add(new PractitionerCalendarPullSyncTarget(integration.Id, integration.ActorId, token.AccessToken!));
                    break;

                // #4562 — a refusal here must DEGRADE, not skip. Skipping is what the old code did for an
                // unreadable credential, and it leaves the integration Connected forever: Settings keeps
                // saying "connected", the practitioner is never told to reconnect, and the next tick
                // repeats the same refused refresh every 15 minutes. That silent-stuck state is exactly
                // what #4525 fixed for adapter failures, and it would have been reintroduced here by the
                // one path that never reaches the adapter at all.
                case GoogleAccessTokenOutcome.RefreshFailed:
                    integration.StartSync();
                    integration.MarkDegraded(IntegrationFailureReason.RefreshFailed);
                    await _integrations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    _logger.LogWarning(
                        "Integration {IntegrationId} degraded — its Google token could not be refreshed.", integration.Id.Value);
                    break;

                // Unreadable stays a SKIP: the blob is undecryptable or malformed, which no reconnect
                // prompt can be derived from honestly — it is a data fault on our side, already logged by
                // the resolver, and degrading on it would blame the practitioner for it.
                default:
                    break;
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

// The credential is no longer read here at all: PractitionerGoogleAccessTokens (#4562) owns decrypting
// it, deciding whether it has expired, refreshing it and persisting the rotation, so all three read paths
// answer that question the same way instead of three minimal payload shapes drifting apart.
