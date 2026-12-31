// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;

namespace FlowOS.Web.Feed;

/// <summary>The places of «Меню» for the signed-in person. A failed read of an optional part leaves that part out; a failed read of the places themselves throws.</summary>
public interface IMenuReader
{
    Task<PersonMenu> ReadAsync(ClaimsPrincipal user, CancellationToken cancellationToken);
}
