// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Application.Queries;

// The host's own view of one class's descriptive facts (#5233), resolved by GetSlotHostDetailQuery.
// Deliberately a separate DTO from EventDetailDto/EventDetailViewModel: those exist to compose the
// STUDENT's booking surface (EventDetailClient pulls in CRM/Payments/Booking/Practitioner for booking
// state, trial eligibility, payment status — none of which SlotDetail's read-only admin view needs).
// This one stays inside Scheduling alone, tenant-scoped like every other admin query on this surface
// (GetSlotForEditQuery) — Hall and StudioInstructor are both Scheduling-owned, so no cross-module
// composition is needed just to show a host their own class's photo/teacher/hall/price.
public sealed record SlotHostDetailDto(
    Guid Id,
    string? InstructorDisplayName,
    string? HallName,
    string? HallPhotoUrl,
    string? CoverImageUrl,
    long? PriceKopecks,
    // #7307 — the start the attendees were first told, when the class has been moved (D13-R5); null otherwise.
    DateTimeOffset? OriginalStart = null,
    // #9115 — the teacher's linked person, so the Web layer can resolve the face; TeacherAvatarRef is filled there (Media is not Scheduling's).
    Guid? InstructorActorId = null,
    string? TeacherAvatarRef = null)
{
    // #3304 — same fallback EventDetailViewModel.HeroImageUrl uses: a class with no cover of its own is
    // not imageless, it happens in a room, and the room has a photo. Empty only when neither exists.
    public string? HeroImageUrl => string.IsNullOrEmpty(CoverImageUrl) ? HallPhotoUrl : CoverImageUrl;
}
