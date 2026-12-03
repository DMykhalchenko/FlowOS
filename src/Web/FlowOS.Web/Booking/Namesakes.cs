// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

/// <summary>D52-X59/X59a — what a roster row shows after a name that another row of the SAME list repeats: the phone tail «•• 45 67» when the viewer may see that person's phone in this
/// place, otherwise null, which the screen says as «номер приховано». A row whose name nobody repeats carries no mark at all and is drawn unchanged.</summary>
public sealed record NamesakeMark(string? PhoneTail);

public static class Namesakes
{
    /// <summary>The positions of the names that occur more than once in one list — compared as a person reads them: trimmed, any run of white space (a tab, a no-break space) read as one space, case ignored. An empty name is no
    /// name (the screen draws a placeholder for it), so it is never anyone's namesake.</summary>
    public static IReadOnlySet<int> Find(IReadOnlyList<string?> names)
    {
        var keys = names.Select(Key).ToList();
        var counts = keys.Where(k => k.Length > 0).CountBy(k => k, StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.OrdinalIgnoreCase);
        return keys.Select((k, i) => (k, i)).Where(x => x.k.Length > 0 && counts[x.k] > 1).Select(x => x.i).ToHashSet();
    }

    private static string Key(string? name) =>
        string.IsNullOrWhiteSpace(name) ? string.Empty : string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
