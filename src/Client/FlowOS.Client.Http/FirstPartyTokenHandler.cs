// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace FlowOS.ClientHttp;

// Puts the access token on every request and, when the server says it is no longer good (401), trades the refresh token once for a new pair and repeats the request.
// Refresh tokens rotate, so two requests refreshing at once would spend the same one twice and end the session (ADR-0032): one refresh at a time, and a request that finds
// the token already renewed by another uses it.
public sealed class FirstPartyTokenHandler(IFirstPartyTokenStore store, IOptions<FirstPartyHttpOptions> options, TimeProvider clock) : DelegatingHandler
{
    private static readonly SemaphoreSlim RefreshGate = new(1, 1);

    private readonly FirstPartyHttpOptions _options = options.Value;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var tokens = await store.ReadAsync(cancellationToken).ConfigureAwait(false) ?? throw new FirstPartySignedOutException();
        if (tokens.AccessExpiresAtUtc <= clock.GetUtcNow())
            tokens = await RefreshAsync(tokens, cancellationToken).ConfigureAwait(false);

        var response = await SendWithAsync(request, tokens.AccessToken, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
            return response;

        response.Dispose();
        tokens = await RefreshAsync(tokens, cancellationToken).ConfigureAwait(false);
        return await SendWithAsync(await CloneAsync(request, cancellationToken).ConfigureAwait(false), tokens.AccessToken, cancellationToken).ConfigureAwait(false);
    }

    private Task<HttpResponseMessage> SendWithAsync(HttpRequestMessage request, string accessToken, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return base.SendAsync(request, cancellationToken);
    }

    private async Task<FirstPartyTokens> RefreshAsync(FirstPartyTokens stale, CancellationToken cancellationToken)
    {
        await RefreshGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var current = await store.ReadAsync(cancellationToken).ConfigureAwait(false) ?? throw new FirstPartySignedOutException();
            if (current.RefreshToken != stale.RefreshToken)
                return current;

            using var form = new HttpRequestMessage(HttpMethod.Post, new Uri(_options.BaseAddress, "/connect/token"))
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "refresh_token",
                    ["client_id"] = _options.ClientId,
                    ["refresh_token"] = current.RefreshToken,
                }),
            };
            using var answer = await base.SendAsync(form, cancellationToken).ConfigureAwait(false);
            if (!answer.IsSuccessStatusCode)
            {
                if (answer.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
                {
                    await store.ClearAsync(cancellationToken).ConfigureAwait(false);
                    throw new FirstPartySignedOutException();
                }

                throw await FirstPartyErrors.ReadAsync(answer, cancellationToken).ConfigureAwait(false);
            }

            using var document = await JsonDocument.ParseAsync(
                await answer.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false);
            var root = document.RootElement;
            var renewed = new FirstPartyTokens(
                root.GetProperty("access_token").GetString()!,
                root.GetProperty("refresh_token").GetString()!,
                clock.GetUtcNow().AddSeconds(root.GetProperty("expires_in").GetInt32()));
            await store.WriteAsync(renewed, cancellationToken).ConfigureAwait(false);
            return renewed;
        }
        finally
        {
            RefreshGate.Release();
        }
    }

    // A request message can be sent once. The ones the shell makes carry JSON, a photo or nothing, all of it in memory, so a copy of the body is enough.
    private static async Task<HttpRequestMessage> CloneAsync(HttpRequestMessage original, CancellationToken cancellationToken)
    {
        var copy = new HttpRequestMessage(original.Method, original.RequestUri) { Version = original.Version };
        if (original.Content is not null)
        {
            var bytes = await original.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            copy.Content = new ByteArrayContent(bytes);
            foreach (var header in original.Content.Headers)
                copy.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        foreach (var header in original.Headers)
            copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
        foreach (var (key, value) in original.Options)
            ((IDictionary<string, object?>)copy.Options)[key] = value;
        return copy;
    }
}
