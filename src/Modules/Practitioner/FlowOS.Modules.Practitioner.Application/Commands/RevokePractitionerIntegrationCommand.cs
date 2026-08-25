// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Ports;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Security;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4417).
// Practitioner-initiated (Settings → Disconnect) and the GDPR-erasure sweep's own per-provider action
// share this one command — the difference is only who calls it and how many times.
public sealed record RevokePractitionerIntegrationCommand(PlatformActorId ActorId, PractitionerIntegrationProvider Provider);

public sealed class RevokePractitionerIntegrationHandler
{
    private readonly IPractitionerIntegrationRepository _repository;
    private readonly IGoogleOAuthClient _oauthClient;
    private readonly ICredentialEncryptionService _encryption;
    private readonly ILogger<RevokePractitionerIntegrationHandler> _logger;

    public RevokePractitionerIntegrationHandler(
        IPractitionerIntegrationRepository repository,
        IGoogleOAuthClient oauthClient,
        ICredentialEncryptionService encryption,
        ILogger<RevokePractitionerIntegrationHandler> logger)
    {
        _repository = repository;
        _oauthClient = oauthClient;
        _encryption = encryption;
        _logger = logger;
    }

    public async Task HandleAsync(RevokePractitionerIntegrationCommand command, CancellationToken cancellationToken)
    {
        var integration = await _repository.FindAsync(command.ActorId, command.Provider, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner_integration.not_found");

        // Best-effort against Google, mandatory locally. A GDPR erasure sweep must delete FlowOS's own
        // copy of the credential even if Google's own revoke call fails (network down, token already
        // invalid at Google's end) — the obligation this handler discharges is "FlowOS no longer holds
        // it", not "Google's own bookkeeping is current".
        if (integration.Credential is { } credential)
        {
            var tokenToRevoke = TryExtractToken(credential, command.ActorId);
            if (tokenToRevoke is not null)
            {
                try
                {
                    await _oauthClient.RevokeAsync(tokenToRevoke, cancellationToken).ConfigureAwait(false);
                }
                catch (InvalidOperationException ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Google token revoke failed for actor {ActorId}/{Provider} — the local credential is deleted anyway.",
                        command.ActorId.Value, command.Provider);
                }
            }
        }

        // Idempotent, and now covers Connected/Degraded/Failed -> Disconnected (see PractitionerIntegration.Revoke).
        integration.Revoke();

        // #4432 — a revoke (practitioner-initiated or the GDPR-erasure sweep) must leave zero orphaned
        // rows in this integration's calendar sync bookkeeping, run unconditionally so a repeated sweep
        // over an already-Disconnected integration still clears any rows a prior partial run left behind.
        await _repository.DeleteCalendarDataAsync(integration.Id, cancellationToken).ConfigureAwait(false);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // Prefer the refresh token (revoking it invalidates the whole grant); fall back to the access token
    // for a credential that, for whatever reason, never held one. A decrypt/parse failure on a stored
    // credential must not block the local revoke below it — this is exactly the situation Revoke() exists
    // to always succeed through, so a corrupt or unreadable blob is logged and skipped, not thrown.
    private string? TryExtractToken(OAuthCredential credential, PlatformActorId actorId)
    {
        try
        {
            var plaintext = _encryption.Decrypt(credential.EncryptedValue, actorId);
            var payload = JsonSerializer.Deserialize<RevocablePayload>(plaintext);
            return payload?.RefreshToken ?? payload?.AccessToken;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            _logger.LogWarning(ex, "Stored credential for actor {ActorId} could not be read — skipping the Google revoke call.", actorId.Value);
            return null;
        }
    }

    // Reads only the two fields this handler needs off the same wire shape
    // HandlePractitionerOAuthCallbackHandler writes (PractitionerGoogleCredentialPayload) — kept as its
    // own minimal record here rather than a shared reference, since the two handlers' only real coupling
    // is "same JSON", not a type either should own on the other's behalf.
    private sealed record RevocablePayload(string? AccessToken, string? RefreshToken);
}
