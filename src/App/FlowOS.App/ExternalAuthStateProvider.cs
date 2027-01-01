// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace FlowOS.App;

// Blazor Hybrid has no cookie and no HttpContext, so the components ask for the user through this provider, as Microsoft's Hybrid guidance describes. It starts
// anonymous. Net11 3.6 signs a person in with WebAuthenticator (ADR-0032) and calls SignIn with the principal built from the access token; sign-out and a revoked
// session call SignOut. Nothing here reads or stores a token: the secure storage is 3.5.
public sealed class ExternalAuthStateProvider : AuthenticationStateProvider, FlowOS.App.Auth.IShellIdentity
{
    private static readonly ClaimsPrincipal Anonymous = new(new ClaimsIdentity());

    private AuthenticationState _state = new(Anonymous);

    public bool IsSignedIn => _state.User.Identity?.IsAuthenticated == true;

    public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(_state);

    public void SignIn(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        _state = new AuthenticationState(user);
        NotifyAuthenticationStateChanged(Task.FromResult(_state));
    }

    public void SignOut()
    {
        _state = new AuthenticationState(Anonymous);
        NotifyAuthenticationStateChanged(Task.FromResult(_state));
    }
}
