// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.ClassCatalogue;

/// <summary>What a catalogue page is, given what is on it (visibility baseline §4.3).</summary>
public enum ClassCataloguePageState
{
    /// <summary>No qualifying class: the page does not exist (404).</summary>
    Absent = 0,

    /// <summary>Some classes, below the line: the page answers, says <c>noindex, follow</c>, and is in no sitemap.</summary>
    Thin = 1,

    /// <summary>A real choice for the fortnight: indexable and in the sitemap.</summary>
    Indexable = 2,
}

/// <summary>
/// The one definition of «a page exists» and «a page may be indexed», with its constants in one place (§4.3). The first layer that
/// reads the real supply (#9976) prints the per-group counts before these numbers are fixed; they are the baseline's proposal
/// until the owner reads that print, and changing them is changing this type, nothing else.
/// </summary>
public static class ClassCatalogueThresholds
{
    /// <summary>Classes in the 14-day window a page needs to be indexable: ten is under one a day.</summary>
    public const int IndexableClasses = 10;

    /// <summary>Teachers a page needs: three is the smallest number that is a choice rather than one person's timetable.</summary>
    public const int IndexableTeachers = 3;

    /// <summary>A page that was indexable stays so until it falls below half the line, so a quiet week does not flip it in and out.</summary>
    public const int KeepClasses = IndexableClasses / 2;

    public const int KeepTeachers = 2;

    /// <summary>The window a page is made of, in days.</summary>
    public const int WindowDays = 14;

    /// <summary>How far the calendar and a chosen date look (D52-C16b). Pages, counts, thresholds and markup stay at <see cref="WindowDays"/>.</summary>
    public const int CalendarDays = 60;

    public static ClassCataloguePageState Evaluate(int classes, int teachers, bool wasIndexable = false)
    {
        if (classes <= 0)
            return ClassCataloguePageState.Absent;

        var (neededClasses, neededTeachers) = wasIndexable
            ? (KeepClasses, KeepTeachers)
            : (IndexableClasses, IndexableTeachers);

        return classes >= neededClasses && teachers >= neededTeachers
            ? ClassCataloguePageState.Indexable
            : ClassCataloguePageState.Thin;
    }
}
