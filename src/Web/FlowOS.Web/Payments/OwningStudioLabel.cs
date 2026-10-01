// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Payments;

// #6748 — how a payment-family row says whose it is: the owning studio follows the amount on the row's detail line.
// Null (a single-studio list) leaves the line exactly as it was.
internal static class OwningStudioLabel
{
    public static string AfterAmount(string amountLine, string? studioName)
        => studioName is { Length: > 0 } ? $"{amountLine} · {studioName}" : amountLine;
}
