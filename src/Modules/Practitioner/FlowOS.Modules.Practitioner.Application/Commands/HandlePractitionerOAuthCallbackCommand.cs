// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Ports;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Security;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// ProviderDenied covers both an explicit consent refusal and any provider-side error query param — the
// aggregate's MarkOAuthFailed does not distinguish the reason, and google-calendar-blueprint.md draws no
// behavioural difference between them either (both leave Failed, dismissable back to Disconnected).
public sealed record HandlePractitionerOAuthCallbackCommand(
    PlatformActorId ActorId, PractitionerIntegrationProvider Provider, string? Code, bool ProviderDenied, string RedirectUri);

// TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001 (#4416). CSRF-state validation is NOT this
// handler's job — the Web endpoint owns it (cookie-based, same convention as MessengerPageConnectEndpoints
// / #3709), because a state mismatch means "we cannot trust this request came from OUR redirect at all,"
// which is a request-authenticity question the endpoint must answer before it has any business calling
// into the domain — by the time this handler runs, the caller is already trusted.
public sealed class HandlePractitionerOAuthCallbackHandler
{
    private readonly IPractitionerIntegrationRepository _repository;
    private readonly IGoogleOAuthClient _oauthClient;
    private readonly ICredentialEncryptionService _encryption;

    public HandlePractitionerOAuthCallbackHandler(
        IPractitionerIntegrationRepository repository, IGoogleOAuthClient oauthClient, ICredentialEncryptionService encryption)
    {
        _repository = repository;
        _oauthClient = oauthClient;
        _encryption = encryption;
    }

    public async Task HandleAsync(HandlePractitionerOAuthCallbackCommand command, CancellationToken cancellationToken)
    {
        var integration = await _repository.FindAsync(command.ActorId, command.Provider, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner_integration.not_found");

        // A denial or a missing code both fail the SAME way, from the caller's point of view: no exchange
        // is attempted, no partial credential is ever constructed, and the aggregate transitions straight
        // to Failed. MarkOAuthFailed refuses from anything but Connecting, which is exactly the guard that
        // makes a replayed/duplicate callback safe to ignore rather than double-fail.
        if (command.ProviderDenied || string.IsNullOrWhiteSpace(command.Code))
        {
            integration.MarkOAuthFailed();
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        GoogleOAuthTokenResult tokens;
        try
        {
            tokens = await _oauthClient.ExchangeCodeAsync(command.Code, command.RedirectUri, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // The exchange itself failed (provider rejected the code, network error, unparseable
            // response) — same outcome as an explicit denial: Failed, no partial credential. The
            // adapter's own error code is swallowed here on purpose (surfaced instead via its own
            // exception type up the Web layer's own logging, not duplicated into the domain's error
            // vocabulary) — this handler's only decision is Connected vs Failed.
            integration.MarkOAuthFailed();
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }

        // OAuthCredential holds exactly one encrypted string (see its own remarks) — access token,
        // refresh token and expiry are bundled into one JSON payload before encryption, the same
        // single-opaque-blob shape #4404's PR used for a two-part secret. Decryption + deserialization is
        // this module's own concern wherever the credential is later USED (no consumer exists yet — the
        // sync-job task this Feature still has open).
        var payload = JsonSerializer.Serialize(new PractitionerGoogleCredentialPayload(
            tokens.AccessToken, tokens.RefreshToken,
            tokens.ExpiresInSeconds > 0 ? DateTimeOffset.UtcNow.AddSeconds(tokens.ExpiresInSeconds) : null));

        var encrypted = _encryption.Encrypt(payload, command.ActorId);
        integration.MarkConnected(OAuthCredential.From(encrypted));

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

// Internal wire shape for the bundled credential blob — never a domain type (OAuthCredential stays an
// opaque string to the aggregate; only this handler and this handler's eventual sibling consumer know
// this JSON shape exists).
internal sealed record PractitionerGoogleCredentialPayload(string AccessToken, string? RefreshToken, DateTimeOffset? ExpiresAtUtc);
