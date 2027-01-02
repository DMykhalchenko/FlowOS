// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;

namespace FlowOS.Web.Offline;

// ADR-0031 item 2 — the ONLY shape that reaches the device: one own booking of the person as a student. Every member is a string because
// offline-snapshot.js keeps a whitelist of string fields; anything this record does not name (money, contacts, notes, a join link, other
// people) cannot be stored, and a member added here is a decision, not an accident.
public sealed record OfflineSnapshotEntry(
    string Title,
    string StartUtc,
    string EndUtc,
    string Place,
    string Format,
    string Status,
    string Organizer,
    string TenantId)
{
    public const string FormatOnline = "online";
    public const string FormatInPerson = "in-person";

    // A booking of the person's own, confirmed and still ahead. The place is the studio's address line; an online class has none, and its
    // join link is never read here.
    public static OfflineSnapshotEntry? From(EnrichedBookingDto booking, DateTimeOffset now)
    {
        if (booking.Status != "Confirmed" || booking.StartUtc < now || booking.SlotCancelled)
            return null;

        var online = string.Equals(booking.Format, "Online", StringComparison.OrdinalIgnoreCase);
        return new OfflineSnapshotEntry(
            booking.SlotTitle,
            booking.StartUtc.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            booking.EndUtc.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            online ? string.Empty : booking.StudioAddress ?? string.Empty,
            online ? FormatOnline : FormatInPerson,
            booking.Status,
            string.IsNullOrWhiteSpace(booking.InstructorDisplayName) ? booking.TenantName : booking.InstructorDisplayName,
            booking.TenantId.ToString());
    }
}
