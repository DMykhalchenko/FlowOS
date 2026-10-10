// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.ValueObjects;

// Which choice a visitor of the booking widget meets first (owner ruling 2026-10-10).
// Persisted as a STRING (BookingDbContext), so values may be reordered or renamed-with-migration freely.
public enum WidgetFirstStep
{
    Discipline,
    Teacher,
}
