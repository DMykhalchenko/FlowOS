// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Localization;

namespace FlowOS.Web.Relationships;

public enum DemandGroupKind
{
    Request,
    Discipline,
}

// One row of «Попит» as the page shows it: a time and a format, or a discipline, with the count and the wizard link of «Створити».
// Nothing here identifies a person — the query result carries no one (INV-PRIV-003).
public sealed record DemandGroup(DemandGroupKind Kind, string Id, string Title, string? Sub, int People, string CreateHref, string? FormatLabel = null, string? Name = null)
{
    // What a person reads. A discipline group's Title stays the taxonomy key (matching, the open request, «nobody leads it»).
    public string Label => Name ?? Title;

    public static IReadOnlyList<DemandGroup> From(SpaceDemandDto demand, Func<string, string>? disciplineName = null)
    {
        var groups = new List<DemandGroup>();

        foreach (var row in demand.SessionRequests)
        {
            var id = $"request:{DemandFormatter.DayCode(row.Day)}:{row.Hour}:{DemandFormatter.FormatCode(row.Format)}";
            var format = SessionInterestFormatter.FormatLabel(row.Format).ToLower(CultureInfo.CurrentCulture);
            groups.Add(new DemandGroup(DemandGroupKind.Request, id, DemandFormatter.RequestTitle(row), format, row.People, DemandFormatter.RequestHref(row), format));
        }

        foreach (var row in demand.DisciplineInterest)
            groups.Add(new DemandGroup(DemandGroupKind.Discipline, $"discipline:{row.Discipline}", row.Discipline, null, row.People, DemandFormatter.DisciplineHref(row), Name: disciplineName?.Invoke(row.Discipline)));

        return groups;
    }
}
