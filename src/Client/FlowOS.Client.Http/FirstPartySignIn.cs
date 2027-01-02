// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace FlowOS.ClientHttp;

// The shell's sign-in and sign-out (ADR-0032): authorization code with PKCE S256 in the system browser, and an RFC 7009 revoke on the way out.
// `http` is a client with NO token handler, because sign-in is what makes the tokens.
public sealed class FirstPartySignIn(
    HttpClient http, IFirstPartyTokenStore tokens, IPendingSignInStore pending, ISignInBrowser browser, IOptions<FirstPartyHttpOptions> options, TimeProvider clock)
{
    private readonly FirstPartyHttpOptions _options = options.Value;

    // Opens the system browser on the sign-in. The answer comes back as a link (the https app link) and goes to CompleteAsync.
    public async Task BeginAsync(CancellationToken cancellationToken)
    {
        var (verifier, challenge) = FirstPartyPkce.Create();
        var state = FirstPartyPkce.NewState();
        pending.Write(new PendingSignIn(state, verifier));

        var asked = new Dictionary<string, string>
        {
            ["response_type"] = "code",
            ["client_id"] = _options.ClientId,
            ["redirect_uri"] = _options.RedirectUri.AbsoluteUri,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
            ["state"] = state,
        };
        if (pending.AsksWho)
            asked["prompt"] = "login";
        var query = string.Join('&', asked.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}"));

        await browser.OpenAsync(new Uri(_options.BaseAddress, $"/connect/authorize?{query}"), cancellationToken).ConfigureAwait(false);
    }

    // True when the link is this sign-in's answer, false when it is anything else (a link to some page of the app): the caller routes it as a deep link then.
    public bool IsCallback(Uri link) =>
        link.Scheme == _options.RedirectUri.Scheme && link.Host == _options.RedirectUri.Host && link.AbsolutePath == _options.RedirectUri.AbsolutePath;

    public async Task CompleteAsync(Uri callback, FirstPartyDevice device, CancellationToken cancellationToken)
    {
        var waiting = pending.Read() ?? throw new FirstPartySignInException("not_waiting");
        pending.Clear();

        var query = System.Web.HttpUtility.ParseQueryString(callback.Query);
        if (query["error"] is { Length: > 0 })
            throw new FirstPartySignInException("refused");

        if (query["state"] is not { } state || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(state), Encoding.UTF8.GetBytes(waiting.State)))
            throw new FirstPartySignInException("state_mismatch");

        if (query["code"] is not { Length: > 0 } code)
            throw new FirstPartySignInException("no_code");

        using var response = await http.PostAsync(new Uri(_options.BaseAddress, "/connect/token"), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = _options.ClientId,
            ["code"] = code,
            ["redirect_uri"] = _options.RedirectUri.AbsoluteUri,
            ["code_verifier"] = waiting.CodeVerifier,
            ["device_id"] = device.Id,
            ["device_label"] = device.Label,
        }), cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false);
        var root = body.RootElement;
        await tokens.WriteAsync(
            new FirstPartyTokens(root.GetProperty("access_token").GetString()!, root.GetProperty("refresh_token").GetString()!, clock.GetUtcNow().AddSeconds(root.GetProperty("expires_in").GetInt32())),
            cancellationToken).ConfigureAwait(false);
        pending.AsksWho = false;
    }

    // Leaves nothing that works: the local tokens are cleared whether or not the server could be reached. The answer says whether the session was ended server-side;
    // false means the device is signed out but the session lives until it expires or the person ends it under «My devices».
    public async Task<bool> SignOutAsync(CancellationToken cancellationToken)
    {
        var current = await tokens.ReadAsync(cancellationToken).ConfigureAwait(false);
        await tokens.ClearAsync(cancellationToken).ConfigureAwait(false);
        pending.Clear();
        pending.AsksWho = true;
        if (current is null)
            return true;

        try
        {
            using var response = await http.PostAsync(new Uri(_options.BaseAddress, "/connect/revoke"), new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = _options.ClientId,
                ["token"] = current.RefreshToken,
            }), cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return false;
        }
    }
}
