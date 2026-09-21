// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Audit;

// ADR-0022 §1: a search term is stored MASKED. A phone or an email typed into a lookup is itself personal
// data, and the audit trail exists to record interest in a person, not to become a second copy of the thing
// searched for. Keeps enough of the edges for an operator to recognise their own search ("+38067***12") and
// never the middle. Short terms keep less: a five-character term with its ends shown is mostly revealed.
public static class SearchTermMask
{
    private const char MaskChar = '*';
    private const int MaskRunLength = 3;
    private const int ShortTermLength = 8;

    public static string Mask(string term)
    {
        var trimmed = term.Trim();
        if (trimmed.Length == 0)
            return string.Empty;

        if (trimmed.Length < ShortTermLength)
            return string.Concat(trimmed.AsSpan(0, 1), new string(MaskChar, MaskRunLength));

        var masked = string.Concat(
            trimmed.AsSpan(0, 3), new string(MaskChar, MaskRunLength), trimmed.AsSpan(trimmed.Length - 2));
        return masked.Length > OperatorAuditEntry.MaxSearchTermLength
            ? masked[..OperatorAuditEntry.MaxSearchTermLength]
            : masked;
    }
}
