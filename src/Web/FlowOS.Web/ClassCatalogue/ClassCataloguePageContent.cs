// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;

using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>
/// One line of a catalogue page (visibility baseline §4.2): when, what, who teaches, where, how much. Names the teacher as the class itself does and carries no booking —
/// nothing about who has booked is on a row, and a count of free places is a later layer's.
/// </summary>
public sealed record ClassCatalogueRow(
    Guid SlotId,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string Title,
    string Group,
    string? Teacher,
    string? SpaceSlug,
    string? SpaceName,
    string? Street,
    long? PriceKopecks,
    bool Online,
    string? Discipline = null,
    int? FreeSeats = null,
    long? TrialKopecks = null,
    Guid? TeacherId = null,
    string? TeacherSlug = null,
    // #7673 (D52-X10 Q3) — a confidential class is listed with one bit, «Є місця» / «Запис закрито», and no count of seats.
    bool Confidential = false,
    // D52-C16b — what a row says beyond the seats: the queue of a full class, the conditions the space marked, the planned outage.
    int QueueLength = 0,
    bool HasShelter = false,
    bool HasGenerator = false,
    string? PowerWindows = null,
    // A queue is the hosting studio's and is not kept for an individual session (WaitlistEntry.Join).
    bool TakesQueue = true);

/// <summary>What a page shows: its rows in time order and the figures its opening sentence is made of.</summary>
public sealed record ClassCataloguePageContent(
    ClassCatalogueTarget Target,
    IReadOnlyList<ClassCatalogueRow> Rows,
    int Teachers,
    int Spaces,
    long? MinPriceKopecks)
{
    public static ClassCataloguePageContent For(ClassCatalogueTarget target, IReadOnlyList<ClassCataloguePlaced> placed)
    {
        var rows = placed
            .Where(p => Belongs(target, p))
            .OrderBy(p => p.Slot.StartUtc)
            .ThenBy(p => p.Slot.Title, StringComparer.Ordinal)
            .ThenBy(p => p.Slot.SlotId) // #11449 — two classes of one title at one start keep one order
            .Select(RowOf)
            .ToList();

        var teachers = placed.Where(p => Belongs(target, p))
            .Select(p => p.Slot.InstructorActorId?.ToString("N") ?? p.Slot.OwnerActorId?.ToString("N") ?? p.Slot.InstructorDisplayName?.Trim().ToLowerInvariant())
            .Where(t => !string.IsNullOrEmpty(t)).Distinct(StringComparer.Ordinal).Count();
        var spaces = rows.Select(r => r.SpaceSlug).Where(s => s is not null).Distinct(StringComparer.Ordinal).Count();
        var priced = rows.Where(r => r.PriceKopecks is > 0).Select(r => r.PriceKopecks!.Value).ToList();

        return new ClassCataloguePageContent(target, rows, teachers, spaces, priced.Count == 0 ? null : priced.Min());
    }

    internal static ClassCatalogueRow RowOf(ClassCataloguePlaced p) => new(
        p.Slot.SlotId, p.Slot.StartUtc, p.Slot.EndUtc, p.Slot.Title, p.Group,
        string.IsNullOrWhiteSpace(p.Slot.InstructorDisplayName) ? null : p.Slot.InstructorDisplayName.Trim(),
        p.Place?.Slug, p.Place?.Name, p.Place?.StreetAddress, p.Slot.PriceKopecks, p.City == ICityReference.OnlineSlug,
        p.Slot.Discipline, p.FreeSeats, p.TrialKopecks, p.Slot.InstructorActorId ?? p.Slot.OwnerActorId, p.TeacherSlug, p.Slot.Confidential, p.QueueLength, p.HasShelter, p.HasGenerator, p.PowerWindows,
        p.Slot.TenantId is not null && p.Slot.EventType != nameof(ScheduleEventType.Individual));

    private static bool Belongs(ClassCatalogueTarget target, ClassCataloguePlaced p) =>
        target.City is not null
        && string.Equals(p.City, target.City, StringComparison.Ordinal)
        && (target.Group is null || string.Equals(p.Group, target.Group, StringComparison.Ordinal) || string.Equals(p.Direction, target.Group, StringComparison.Ordinal))
        && (target.District is null || string.Equals(p.District, target.District, StringComparison.Ordinal));
}
