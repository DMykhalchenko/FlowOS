// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Platform;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>One class the catalogue placed on a page: which city and group it belongs to, the public slot, and the listable place that hosts it (null for a teacher's own online class).</summary>
public sealed record ClassCataloguePlaced(string City, string Group, PublicSlotDto Slot, ListablePlaceRef? Place)
{
    /// <summary>Seats still free (capacity minus confirmed bookings); null when the class declares no capacity. A count of free places is the only thing a page derives from students (baseline §4.2).</summary>
    public int? FreeSeats { get; init; }

    /// <summary>What the first class costs at the hosting space: null when the space offers no trial, 0 when it is free, else the discounted price in kopecks.</summary>
    public long? TrialKopecks { get; init; }

    /// <summary>The slug of the teacher's public profile — only an Active, listed one (the same list the sitemap reads), so a link never leads to a page that answers 404 or is not indexed; null otherwise.</summary>
    public string? TeacherSlug { get; init; }

    /// <summary>The taxonomy direction of the class — what a direction page (#13166) is chosen by.</summary>
    public string? Direction { get; init; }

    /// <summary>The district of the hosting space (#10317): its stored slug while it is on the list of the city the class is placed in, else null — an online class has none.</summary>
    public string? District { get; init; }
}

/// <summary>The supply of the catalogue together with the classes behind its counts.</summary>
public sealed record ClassCataloguePlacement(ClassCatalogueSupply Supply, IReadOnlyList<ClassCataloguePlaced> Classes);
