// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.CRM.Application.Imports;

// Google v2 G1 (#10255) — which column of a table holds what, read from its header row. Recognises the two Google Contacts export layouts
// («First Name / Last Name / Phone 1 - Value / E-mail 1 - Value» and the older «Given Name / Family Name / Name»), plain Ukrainian and English
// headers, and leaves everything else alone. A table with no recognisable header is read by the SHAPE of its cells instead (see the handler).
public sealed record ClientImportColumns(
    IReadOnlyList<int> First,
    IReadOnlyList<int> Last,
    IReadOnlyList<int> Full,
    IReadOnlyList<int> Phone,
    IReadOnlyList<int> Email,
    bool IsGoogleContacts)
{
    public bool HasNameColumns => First.Count + Last.Count + Full.Count > 0;

    // A header row is one where at least one cell is a known column name.
    public static ClientImportColumns? TryRead(string[] header)
    {
        var first = new List<int>();
        var last = new List<int>();
        var full = new List<int>();
        var phone = new List<int>();
        var email = new List<int>();
        var googleSignals = 0;

        for (var i = 0; i < header.Length; i++)
        {
            var h = Normalize(header[i]);
            switch (h)
            {
                case "first name" or "given name" or "імя" or "ім я" or "first":
                    first.Add(i);
                    if (h is "first name" or "given name") googleSignals++;
                    break;
                case "last name" or "family name" or "прізвище" or "last" or "surname":
                    last.Add(i);
                    if (h is "last name" or "family name") googleSignals++;
                    break;
                case "name" or "full name" or "піб" or "імя та прізвище" or "учень" or "студент" or "client" or "клієнт":
                    full.Add(i);
                    break;
                default:
                    if (IsPhoneHeader(h)) phone.Add(i);
                    else if (IsEmailHeader(h)) email.Add(i);
                    if (h.StartsWith("phone ", StringComparison.Ordinal) && h.EndsWith("value", StringComparison.Ordinal)) googleSignals++;
                    if ((h.StartsWith("e mail ", StringComparison.Ordinal) || h.StartsWith("email ", StringComparison.Ordinal)) && h.EndsWith("value", StringComparison.Ordinal)) googleSignals++;
                    break;
            }
        }

        // Any recognised column makes the row a header: a table with phone and email columns but no name column still has a header, and its
        // rows then fail visibly for the missing name instead of the header being read as a student.
        return first.Count + last.Count + full.Count + phone.Count + email.Count > 0
            ? new ClientImportColumns(first, last, full, phone, email, googleSignals >= 2)
            : null;
    }

    // «Phone 1 - Value» and «Phone 2 - Value» carry numbers; «Phone 1 - Label» / «- Type» carry the word «Mobile» and must not be read as one.
    private static bool IsPhoneHeader(string h) =>
        h is "phone" or "телефон" or "тел" or "мобільний" or "номер телефону" or "mobile" or "phone number"
        || (h.StartsWith("phone ", StringComparison.Ordinal) && h.EndsWith("value", StringComparison.Ordinal));

    private static bool IsEmailHeader(string h) =>
        h is "email" or "e mail" or "пошта" or "електронна пошта" or "email address"
        || ((h.StartsWith("e mail ", StringComparison.Ordinal) || h.StartsWith("email ", StringComparison.Ordinal)) && h.EndsWith("value", StringComparison.Ordinal));

    // Lower-case, every apostrophe variant and punctuation run folded to a space or dropped, so «Ім'я», «Ім’я» and «Імʼя» read alike.
    public static string Normalize(string header)
    {
        var chars = header.Trim().ToLowerInvariant()
            .Where(c => c is not ('\'' or '’' or 'ʼ' or '`'))
            .Select(c => char.IsLetterOrDigit(c) ? c : ' ');
        return string.Join(' ', new string([.. chars]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
