// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Primitives;

namespace FlowOS.Web.Caching;

// An output-cache policy for an AUTHENTICATED, tenant-scoped read. The framework's default policy refuses to cache
// an authenticated request at all, so a named policy built on it either never hits or — as these two did while
// UseOutputCache() ran before UseAuthentication() — caches under an anonymous principal and hands one tenant's
// answer to every other caller, signed in or not. This policy is only meaningful AFTER authentication and
// authorization: the entry is keyed by the caller's tenant claim and by the full query, and a request with no
// tenant claim is never cached, so two callers we cannot tell apart never share an entry.
internal sealed class TenantReadCachePolicy(TimeSpan lifetime) : IOutputCachePolicy
{
    public ValueTask CacheRequestAsync(OutputCacheContext context, CancellationToken cancellationToken)
    {
        var request = context.HttpContext.Request;
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
            return ValueTask.CompletedTask;

        var user = context.HttpContext.User;
        var tenant = user.FindFirst("tenant_id")?.Value ?? user.FindFirst("tenantId")?.Value;
        if (user.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(tenant))
            return ValueTask.CompletedTask;

        context.EnableOutputCaching = true;
        context.AllowCacheLookup = true;
        context.AllowCacheStorage = true;
        context.AllowLocking = true;
        context.ResponseExpirationTimeSpan = lifetime;
        context.CacheVaryByRules.QueryKeys = "*";
        context.CacheVaryByRules.VaryByValues["tenant"] = tenant;
        return ValueTask.CompletedTask;
    }

    public ValueTask ServeFromCacheAsync(OutputCacheContext context, CancellationToken cancellationToken) =>
        ValueTask.CompletedTask;

    // Only a plain 200 is worth keeping: a 400 "tenant.context_required" or a 403 must not be replayed to the next caller.
    public ValueTask ServeResponseAsync(OutputCacheContext context, CancellationToken cancellationToken)
    {
        var response = context.HttpContext.Response;
        if (response.StatusCode != StatusCodes.Status200OK || !StringValues.IsNullOrEmpty(response.Headers.SetCookie))
            context.AllowCacheStorage = false;

        return ValueTask.CompletedTask;
    }
}
