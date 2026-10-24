// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Web.Errors;

// D32-E4 / D32-K-E4 (DEC-292, #7529) — the code a person reads out to support from /error/500. It is the request's
// CorrelationId (the same id every Serilog line of that request carries), so support can find the log lines from
// the code alone, and it is OPAQUE: an identifier, never a message, a type name or a stack.
//
// The id may arrive from the client (`X-Correlation-Id`), so nothing here trusts its shape: only a short run of
// letters, digits and dashes is ever shown or carried, and the return path is accepted only as a local path.
internal static partial class ErrorReference
{
    internal const string CookieName = "flowos-error-ref";
    internal const string FromCookieName = "flowos-error-from";
    internal const int DisplayLength = 8;

    [GeneratedRegex("^[A-Za-z0-9-]{8,64}$")]
    private static partial Regex IdShape();

    internal static bool IsValid(string? id) => id is not null && IdShape().IsMatch(id);

    // «7F3A-21C0» — the first eight characters, in groups of four. Enough to find the request by prefix; short enough
    // to read over the phone.
    internal static string Display(string id)
    {
        var chars = new string([.. id.Where(char.IsLetterOrDigit).Take(DisplayLength)]).ToUpperInvariant();
        return chars.Length <= 4 ? chars : $"{chars[..4]}-{chars[4..]}";
    }

    // The page the failure happened on, to offer «Спробувати ще раз». A local path only — never another origin, never
    // an error page (a retry that lands on /error/500 again is a loop, not a retry).
    internal static string? LocalReturnPath(string? path) =>
        path is { Length: > 0 and <= 512 }
        && path[0] == '/'
        && !path.StartsWith("//", StringComparison.Ordinal)
        && !path.StartsWith("/\\", StringComparison.Ordinal)
        && !path.StartsWith("/error", StringComparison.OrdinalIgnoreCase)
        && !path.Any(char.IsControl)
            ? path
            : null;
}
