// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

// D52-X91 — who leads, in this space, a discipline its students asked for. One class of the space as the rule reads it: the discipline key the slot carries,
// when it starts, and who leads it (the roster instructor, or for a visiting practitioner's slot its owner) as a stable key plus the name to show.
public sealed record DemandLeadClass(string? Discipline, DateTimeOffset StartUtc, Guid LeaderKey, string LeaderName);

public sealed record DemandLeader(string Name, IReadOnlyList<string> Disciplines);

// Leaders is empty only when no class of the period covers the interest — the one state that reads «ніхто не веде» and offers «Шукати викладача».
// LastClassUtc is set when every covering class is already past: the sheet then says «Останнє заняття — …».
public sealed record DemandLead(IReadOnlyList<DemandLeader> Leaders, DateTimeOffset? LastClassUtc)
{
    public bool NobodyLeads => Leaders.Count == 0;
}

public static class DemandLeadRule
{
    // Only the family covers: Group is the direction, and a discipline without a family would otherwise share one with every other of its direction (Painting led by Pottery).
    public static string? FamilyOf(FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader catalogue, string key) =>
        catalogue.TryGet(FlowOS.BuildingBlocks.Domain.Catalogue.CatalogueKind.Discipline, key, out var entry) ? entry.Family : null;

    public static readonly TimeSpan PastPeriod = TimeSpan.FromDays(7 * 8);

    // familyOf: the taxonomy family of a discipline key, or null. Both the interest and the slot carry a key («Hatha», «Yoga»), never a display name; two keys
    // cover each other when they are the same key or share a family, whichever of them is the narrower one.
    public static DemandLead Resolve(string interest, IEnumerable<DemandLeadClass> classes, DateTimeOffset now, Func<string, string?> familyOf)
    {
        var from = now - PastPeriod;
        var covering = classes
            .Where(c => !string.IsNullOrWhiteSpace(c.Discipline) && c.StartUtc >= from && Covers(interest, c.Discipline!, familyOf))
            .ToList();
        if (covering.Count == 0)
            return new DemandLead([], null);

        var future = covering.Where(c => c.StartUtc > now).ToList();
        var counted = future.Count > 0 ? future : covering;
        var leaders = counted
            .GroupBy(c => c.LeaderKey)
            .Select(g => new DemandLeader(
                g.OrderBy(c => c.StartUtc).First().LeaderName,
                [.. g.OrderBy(c => c.StartUtc).Select(c => c.Discipline!).Distinct(StringComparer.OrdinalIgnoreCase)]))
            .OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new DemandLead(leaders, future.Count > 0 ? null : counted.Max(c => c.StartUtc));
    }

    public static bool Covers(string interest, string slotDiscipline, Func<string, string?> familyOf)
    {
        if (string.Equals(interest, slotDiscipline, StringComparison.OrdinalIgnoreCase))
            return true;

        var family = familyOf(interest);
        return family is not null && string.Equals(family, familyOf(slotDiscipline), StringComparison.OrdinalIgnoreCase);
    }
}
