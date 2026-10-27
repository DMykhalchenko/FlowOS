// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Circuits;

// DEC-296 item 4 (#7540) — what a suspended space's signed-in user may do INSIDE a Blazor circuit. The HTTP half is
// TenantSuspensionMiddleware; this is the half the middleware cannot see: after `/_blazor` connects, every click,
// input and JS callback is a hub message, so the one place that refuses a write from the browser is the hub.
//
// Not the persistence layer, on purpose: a SaveChanges guard keyed on the tenant would also refuse what the platform
// does FOR that tenant — a payment webhook for a class booked before the suspension, the sweepers, the outbox
// handlers — and «booked classes are never cancelled by the platform» (D33-T2) is a promise about exactly those.
internal static class SuspendedCircuitPolicy
{
    // The hub methods that carry a user's action. Everything else (rendering acknowledgements, the result of a call
    // the server made, location changes) is the circuit working, not the user acting.
    private static readonly string[] UserActions = ["DispatchBrowserEvent", "BeginInvokeDotNetFromJS"];

    // Where a suspended owner may act: the tariff page, so that «Оплатити тариф» pays.
    private static readonly string[] ActionPages = ["/admin/settings/billing/plans"];

    internal static bool IsUserAction(string hubMethod) =>
        UserActions.Contains(hubMethod, StringComparer.Ordinal);

    internal static bool MayAct(string? path)
    {
        var trimmed = path?.TrimEnd('/') ?? string.Empty;
        return ActionPages.Contains(trimmed, StringComparer.OrdinalIgnoreCase);
    }

    // The page the circuit is on, taken from the two hub methods that announce it: the start of the circuit and every
    // later navigation. Null for any other method, so a caller keeps what it already knew.
    internal static string? PathAnnounced(string hubMethod, IReadOnlyList<object?> arguments)
    {
        var index = hubMethod switch
        {
            "StartCircuit" => 1,
            "OnLocationChanged" => 0,
            _ => -1,
        };

        if (index < 0 || index >= arguments.Count || arguments[index] is not string uri)
            return null;

        return Uri.TryCreate(uri, UriKind.RelativeOrAbsolute, out var parsed)
            ? (parsed.IsAbsoluteUri ? parsed.AbsolutePath : uri.Split('?', '#')[0])
            : null;
    }
}
