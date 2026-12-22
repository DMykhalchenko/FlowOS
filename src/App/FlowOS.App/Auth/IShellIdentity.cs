// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;

namespace FlowOS.App.Auth;

// What the components are told about the person: the shell's AuthenticationStateProvider implements it.
public interface IShellIdentity
{
    void SignIn(ClaimsPrincipal user);

    void SignOut();
}
