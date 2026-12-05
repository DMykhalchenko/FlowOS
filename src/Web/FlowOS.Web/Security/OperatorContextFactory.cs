// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Middleware;

namespace FlowOS.Web.Security;

/// <summary>
/// Builds the <see cref="OperatorContext"/> ADR-0022 requires of every operator action, from the signed-in
/// principal — the ONE place a claim becomes an operator identity, so an audit entry's actor is never
/// something a page or an endpoint assembled by hand (or accepted from a client).
/// </summary>
/// <remarks>
/// Throws rather than falling back to a placeholder when the principal carries no account id: an audit entry
/// attributed to "unknown" is the same as no entry, and a request that passed the platform-admin policy always
/// has one, so its absence means something upstream is wrong and the action must not proceed.
/// </remarks>
internal static class OperatorContextFactory
{
    internal static OperatorContext From(ClaimsPrincipal user, string? correlationId = null)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(raw, out var accountId) || accountId == Guid.Empty)
            throw new InvalidOperationException("platform.operator_identity_missing");

        return new OperatorContext(PlatformActorId.From(accountId), correlationId);
    }

    /// <summary>The endpoint form: an identity problem is an answer the caller can return, not an unhandled 500.</summary>
    internal static bool TryFrom(HttpContext http, out OperatorContext? context)
    {
        try
        {
            context = From(http);
            return true;
        }
        catch (InvalidOperationException)
        {
            context = null;
            return false;
        }
    }

    /// <summary>
    /// #12190 (DEC-137 §7) — the actor an audit string records: the account id, never <c>Identity.Name</c> (the key, which may be a phone or
    /// <c>tg-&lt;id&gt;</c>) nor the e-mail claim. <paramref name="fallback"/> only where a caller kept one for a principal with no account id.
    /// </summary>
    internal static string ActorRef(ClaimsPrincipal user, string fallback)
        => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId) && accountId != Guid.Empty
            ? accountId.ToString()
            : fallback;

    internal static OperatorContext From(HttpContext http)
        => From(http.User, http.Items[CorrelationIdMiddleware.HttpContextKey]?.ToString());
}
