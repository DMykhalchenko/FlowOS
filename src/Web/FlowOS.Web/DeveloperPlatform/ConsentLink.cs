// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Application.Consent;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Web.DeveloperPlatform;

// The query an app sends the person with (ADR-0028 §3): authorization code, PKCE S256 and a state, nothing else.
public sealed record ConsentLink(
    string? ClientId, string? RedirectUri, string? ResponseType, string? Scope, string? State,
    string? CodeChallenge, string? CodeChallengeMethod)
{
    public const int StateMaxLength = 512;

    // Null when anything is missing or is not what the protocol offers.
    public ConsentRequest? ToRequest()
    {
        if (!Guid.TryParse(ClientId, out var clientId)
            || string.IsNullOrEmpty(RedirectUri) || string.IsNullOrEmpty(CodeChallenge)
            || ResponseType != "code" || CodeChallengeMethod != "S256"
            || State is not { Length: > 0 and <= StateMaxLength })
            return null;

        var asked = new List<AppScope>();
        foreach (var name in (Scope ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (PublicApiEndpoints.ScopeOf(name) is not { } scope)
                return null;
            asked.Add(scope);
        }

        return new ConsentRequest(clientId, RedirectUri, CodeChallenge, asked);
    }
}
