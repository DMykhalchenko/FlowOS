// SPDX-License-Identifier: Apache-2.0
using System.ComponentModel;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Platform;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>One class the catalogue placed on a page: which city and group it belongs to, the public slot, and the listable place that hosts it (null for a teacher's own online class).</summary>
public sealed record ClassCataloguePlaced(string City, string Group, PublicSlotDto Slot, ListablePlaceRef? Place)
{
    /// <summary>Seats still free (capacity minus confirmed bookings); null when the class declares no capacity. A count of free places is the only thing a page derives from students (baseline §4.2).</summary>
    public int? FreeSeats { get; init; }

    /// <summary>How many people wait for a seat; 0 while the class has free seats and for a confidential class, which gives no count (D52-C16b).</summary>
    public int QueueLength { get; init; }

    /// <summary>The hosting space marked a shelter in its card (D52-C16b: no mark, no icon).</summary>
    public bool HasShelter { get; init; }

    /// <summary>The hosting space marked an emergency power source.</summary>
    public bool HasGenerator { get; init; }

    /// <summary>The planned outage that overlaps this class («18:00–22:00»), or null when there is nothing to say (DEC-409, amended 2026-12-19).</summary>
    public string? PowerWindows { get; init; }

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
// #11840: immutable, so HybridCache hands out this instance and does not serialize a copy of it on every read.
[ImmutableObject(true)]
public sealed record ClassCataloguePlacement(ClassCatalogueSupply Supply, IReadOnlyList<ClassCataloguePlaced> Classes)
{
    /// <summary>The classes of the calendar's longer window (D52-C16b); <see cref="Classes"/> is its first fortnight.</summary>
    public IReadOnlyList<ClassCataloguePlaced> Calendar { get; init; } = Classes;

    /// <summary>
    /// The sixty days read once, cut back to what the pages are made of: the counts, the pages and the linked classes are those of <paramref name="fortnight"/>,
    /// and every class stays in <see cref="Calendar"/>.
    /// </summary>
    internal ClassCataloguePlacement Windowed(ClassCatalogueSupply fortnight, DateTimeOffset until) =>
        this with { Supply = fortnight, Classes = [.. Classes.Where(c => c.Slot.StartUtc < until)], Calendar = Classes };
}
