// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Web.Errors;

/// A domain rejection, already turned into something a person can read.
/// <param name="Code">The dot-namespaced code the aggregate threw. For logs and tests — never for the UI.</param>
/// <param name="Message">A real, translated sentence. Empty when <paramref name="IsKnown"/> is false.</param>
/// <param name="IsKnown">
/// False when the localizer has no sentence for this code. The surface must then show its own generic
/// message: a raw error code is a technical value, and those never go in front of a person (AGENTS.md).
/// </param>
public sealed record DomainRejection(string Code, string Message, bool IsKnown);

// THE CIRCUIT'S TWIN OF `DomainProblemDetailsMiddleware` (#2708).
//
// A domain rejection on an HTTP path has been safe for a long time: the middleware catches ANY
// dot-namespaced `InvalidOperationException` and returns a localized RFC-7807 response. No endpoint can be
// killed by a rejection it forgot to name.
//
// A Blazor Server circuit never reaches that middleware. A component's event handler runs over SignalR, not
// the request pipeline — so the identical throw that becomes a polite 400 on an endpoint reaches the
// `<ErrorBoundary>` and KILLS THE PAGE. The surface catches the codes its author happened to think of, one
// `when (ex.Message == …)` arm at a time, and anything else — including every invariant the domain adds
// LATER — escapes.
//
// That is a defect by construction, not by mistake: `InvalidOperationException` with a dot-namespaced key is
// the SANCTIONED way for a module to say no, so each new invariant is a new way to crash a surface written
// before it. Nobody has to err. The domain merely has to grow.
//
// The vocabulary was already there. `DomainErrorLocalizer`'s own docstring says it exists «so domain errors
// shown in the Blazor UI honour the user's selected language» — it was BUILT for the UI and never connected
// to it. #2648 is the proof: `tenant.invalid_telephone` already had a finished translated sentence sitting
// in the localizer while the page died instead of showing it.
//
// So this is not a new mechanism. It is the same net, hung on the side that had none.
public static class DomainAction
{
    /// Runs the action. Returns null when it succeeded, or the rejection — localized — when the domain refused.
    public static async Task<DomainRejection?> TryAsync(Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(false);
            return null;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return Describe(ex.Message);
        }
    }

    /// The value-returning twin. On rejection the value is `default` and the rejection is set.
    public static async Task<(T? Value, DomainRejection? Rejection)> TryAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return (await action().ConfigureAwait(false), null);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return (default, Describe(ex.Message));
        }
    }

    private static DomainRejection Describe(string code) =>
        DomainErrorLocalizer.TryLocalize(code, out var message)
            ? new DomainRejection(code, message, IsKnown: true)
            : new DomainRejection(code, string.Empty, IsKnown: false);
}
