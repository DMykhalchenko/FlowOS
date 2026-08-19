// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Profile;

// Composition-root read model for the unified Profile hero (#1753/#1754). Carries RAW numbers —
// the UI owns Ukrainian pluralization of PracticeYears ("практикує N років") and ClassCount.
public sealed record ProfileHeroDto(
    string DisplayName,
    string? Location,
    // The practitioner's self-declared «Про себе» text (#2773); null for a student hero (a student has no
    // practitioner bio) and for a practitioner who hasn't written one.
    string? Bio,
    int? PracticeYears,
    int ClassCount,
    bool ShowPracticeTime,
    bool ShowGallery,
    IReadOnlyList<string> GalleryRefs,
    string? AvatarRef,
    IReadOnlyList<string> DisciplineNames,
    string PrimaryElement,
    // The account's real discipline-element blend (element → normalized weight) — drives the nebula aura
    // HUE (#2063). Empty when no discipline carries an element. PrimaryElement = the blend's dominant.
    IReadOnlyDictionary<string, double> AuraWeights,
    bool IsHost,
    string? Slug,
    // Role-scoped event lists for the hero (#2150): a student's «Останні заняття» (attended,
    // teacher-focus), a practitioner/host's «Де викладала»/«Заняття у студії» (taught). Joined at the
    // composition root from Attendance occurrence refs + Scheduling detail. Empty until events exist.
    IReadOnlyList<ProfileEventItemDto> AttendedEvents,
    IReadOnlyList<ProfileEventItemDto> TaughtEvents,
    // Host-only: the studio's halls (name · capacity). Empty for non-host or when no host tenant is
    // supplied. #2150.
    IReadOnlyList<HallSummary> Halls,
    // #3310 — the practitioner's designated default gallery photo; the hero drum opens centred on it.
    // Null (undesignated, and always for a student hero, which carries no gallery) → the middle tile.
    string? DefaultGalleryRef = null);
