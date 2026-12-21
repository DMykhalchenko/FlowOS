// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Payments;

// #6748 — how a payment-family row says whose it is. Since #6846 the amount is the row's essence line, so the owning
// studio no longer follows it: it is the detail line, alone or after a lead («з 900 ₴ · Студія»). Null (a
// single-studio list) leaves the line exactly as the lead alone.
internal static class OwningStudioLabel
{
    public static string? Detail(string? lead, string? studioName) => (lead, studioName) switch
    {
        ({ Length: > 0 }, { Length: > 0 }) => $"{lead} · {studioName}",
        ({ Length: > 0 }, _) => lead,
        (_, { Length: > 0 }) => studioName,
        _ => null,
    };
}
