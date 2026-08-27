// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Web.Practitioner;

public enum PractitionerGoogleCallOutcome
{
    Succeeded = 0,

    // Google refused the call and the refresh grant could not produce a new token either (revoked
    // consent, no refresh token, rotated secret). Only a reconnect fixes this.
    RefreshFailed = 1,

    // Any other refusal, INCLUDING a 401 that survived a successful refresh — a brand-new token that
    // Google still rejects is not a token problem, so calling it RefreshFailed would send the
    // practitioner to reconnect for something reconnecting will not fix.
    ProviderError = 2,
}

public sealed record PractitionerGoogleCallResult<T>(
    PractitionerGoogleCallOutcome Outcome, T? Value, InvalidOperationException? Failure)
{
    public static PractitionerGoogleCallResult<T> Succeeded(T value) => new(PractitionerGoogleCallOutcome.Succeeded, value, null);
}

// TRC-GOOGLE-CALENDAR-001 (#4570) — the REACTIVE half of google-calendar-blueprint.md's "Google API 401
// (token expired) | Attempt silent refresh; on failure -> Degraded".
//
// #4562 shipped the proactive half: PractitionerGoogleAccessTokens refreshes when the STORED ExpiresAtUtc
// says the token has died. That covers the scheduled case and nothing else — a 401 arriving on a token
// whose stored expiry still looks fine (clock skew, a grant Google invalidated early, a secret rotated
// server-side) is precisely the case where the stored expiry is the thing that is wrong, so no amount of
// reading it beforehand can answer it. Only Google's own answer can.
//
// Lives in Web because it composes two modules that may not reference one another: the exception type is
// Integrations', the credential is Practitioner's (AGENTS.md).
public sealed class PractitionerGoogleCalendarCall
{
    private readonly IPractitionerIntegrationRepository _integrations;
    private readonly PractitionerGoogleAccessTokens _tokens;
    private readonly ILogger<PractitionerGoogleCalendarCall> _logger;

    public PractitionerGoogleCalendarCall(
        IPractitionerIntegrationRepository integrations,
        PractitionerGoogleAccessTokens tokens,
        ILogger<PractitionerGoogleCalendarCall> logger)
    {
        _integrations = integrations;
        _tokens = tokens;
        _logger = logger;
    }

    /// <summary>
    /// Runs one Google Calendar call and, on a 401, refreshes the integration's credential ONCE and runs
    /// it again with the new token. A 401 on the retry is reported, never refreshed a second time.
    /// </summary>
    public async Task<PractitionerGoogleCallResult<T>> ExecuteAsync<T>(
        PractitionerIntegrationId integrationId, string accessToken,
        Func<string, CancellationToken, Task<T>> call, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            return PractitionerGoogleCallResult<T>.Succeeded(await call(accessToken, cancellationToken).ConfigureAwait(false));
        }
        catch (GoogleCalendarApiException ex) when (ex.IsUnauthorized)
        {
            GoogleAccessTokenResult refreshed;
            try
            {
                var integration = await _integrations.FindByIdAsync(integrationId, cancellationToken).ConfigureAwait(false);
                if (integration is null)
                    return new PractitionerGoogleCallResult<T>(PractitionerGoogleCallOutcome.ProviderError, default, ex);

                refreshed = await _tokens.RefreshAsync(integration, now, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception refreshFailure) when (refreshFailure is not OperationCanceledException)
            {
                // The refresh does more than call Google: it decrypts, re-encrypts, calls RotateCredential
                // (which REFUSES a disconnected integration) and saves. Any of those can throw, and none of
                // it is this one call's business to propagate — an escape here would abort the whole
                // 15-minute pull run for every other practitioner, or re-throw into the outbox drain and
                // be retried forever on a fault a retry cannot clear.
                _logger.LogWarning(
                    refreshFailure, "Refreshing the credential for integration {IntegrationId} after a 401 failed.", integrationId.Value);
                return new PractitionerGoogleCallResult<T>(PractitionerGoogleCallOutcome.RefreshFailed, default, ex);
            }

            if (refreshed.Outcome != GoogleAccessTokenOutcome.Available)
            {
                _logger.LogWarning(
                    ex, "Google refused the call for integration {IntegrationId} with 401 and the refresh did not produce a usable token ({Outcome}).",
                    integrationId.Value, refreshed.Outcome);
                return new PractitionerGoogleCallResult<T>(PractitionerGoogleCallOutcome.RefreshFailed, default, ex);
            }

            // One retry, and RetryOnceAsync does NOT refresh — so a second 401 comes back as
            // ProviderError. "Exactly one refresh" is therefore a property of the control flow (there is
            // no second path to the refresh) rather than of a counter someone has to keep correct.
            return await RetryOnceAsync(call, refreshed.AccessToken!, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            return new PractitionerGoogleCallResult<T>(PractitionerGoogleCallOutcome.ProviderError, default, ex);
        }
    }

    /// <summary>Void-returning overload for the adapter's update/delete verbs.</summary>
    public Task<PractitionerGoogleCallResult<bool>> ExecuteAsync(
        PractitionerIntegrationId integrationId, string accessToken,
        Func<string, CancellationToken, Task> call, DateTimeOffset now, CancellationToken cancellationToken) =>
        ExecuteAsync(
            integrationId, accessToken,
            async (token, ct) =>
            {
                await call(token, ct).ConfigureAwait(false);
                return true;
            },
            now, cancellationToken);

    private static async Task<PractitionerGoogleCallResult<T>> RetryOnceAsync<T>(
        Func<string, CancellationToken, Task<T>> call, string accessToken, CancellationToken cancellationToken)
    {
        try
        {
            return PractitionerGoogleCallResult<T>.Succeeded(await call(accessToken, cancellationToken).ConfigureAwait(false));
        }
        catch (InvalidOperationException ex)
        {
            return new PractitionerGoogleCallResult<T>(PractitionerGoogleCallOutcome.ProviderError, default, ex);
        }
    }
}
