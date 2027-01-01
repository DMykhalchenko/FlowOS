// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Integrations;

/// <summary>
/// The cookie notice was answered with a refusal of marketing after a form had been sent (DEC-456, rule 3, #13976): what this browser left for Meta is deleted.
/// A door of its own because the notice stands on every page, also on those without a circuit.
/// </summary>
internal static class AdRefusalEndpoints
{
    public static WebApplication MapAdRefusalEndpoints(this WebApplication app)
    {
        // A same-site POST from consent.js. The visitor cookie is SameSite=Lax, so another site's POST comes without it and deletes nothing.
        app.MapPost("/public/ads/refuse", RefuseAsync)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("anonymous");
        return app;
    }

    internal static async Task<IResult> RefuseAsync(HttpContext context, IAdPermissionsClient permissions, CancellationToken cancellationToken)
    {
        if (AdDoor.KeyOf(context.Request) is { } visitor)
        {
            await permissions.WithdrawAllAsync(visitor, cancellationToken);
            // Last: while the cookie stands, the next page asks again.
            AdDoor.Forget(context.Response);
        }

        return Results.NoContent();
    }
}
