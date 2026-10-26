// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Modules.Payments.Domain.ValueObjects;

/// <summary>
/// Masked, human-recognizable description of where a tenant's settled funds land (e.g. "IBAN •• 4821 ·
/// ФОП Іванов І.І."). FlowOS neither executes nor reconciles payout — the real account is configured at
/// the bank's own merchant cabinet — so only a display descriptor belongs here, never a full IBAN/PAN.
/// </summary>
public readonly partial record struct PayoutDestination(string MaskedAccountDisplay, string? RecipientDisplayName)
{
    // INV-PAY-015 — a positive format, so a full IBAN/PAN is refused by construction rather than by a digit-run
    // heuristic: exactly one digit run, of four ASCII digits, always preceded by mask characters. [0-9], not \d,
    // because .NET's \d matches digits of other scripts; \z, not $, because $ also matches before a final newline.
    public static bool IsValidDisplay(string display) => MaskedDisplayFormat().IsMatch(display);

    [GeneratedRegex(@"^(?:\p{L}{2,16} )?[•*]{2,8} ?[0-9]{4}(?: · [\p{L} .'\-]{1,64})?\z")]
    private static partial Regex MaskedDisplayFormat();
}
