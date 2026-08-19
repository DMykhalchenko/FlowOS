// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

public enum TrustActType
{
    BookingMadeOnTime,
    SessionCompleted,
    AttendanceConfirmed,
    ReviewLeftForSession,
    CancellationWithSufficientNotice,
    LateCancellation,
    NoShow,
    PorukaGranted,
    SubstitutionHandledWithNotice,
    ModulePublished,
    ModuleInstalled,
    ModuleDeprecatedWithNotice,
    ModuleAbandonedWithoutNotice,

    // Trust-ledger blueprint Open Q5 — sentiment (Attendance.TrustSentiment) maps to one of these
    // four act types by (edgeKind, sentiment); the ledger still resolves magnitude from governed
    // config (DEC-024/DEC-027), never from the caller. All four are priced symmetrically, ±1
    // (DEC-078): equal magnitude with opposite sign is the ABSENCE of a value judgment, which is what
    // DEC-027 means by neutral — any other ratio asserts that breaking weighs differently from
    // keeping and stays the community's call. LateCancellation/NoShow/ModuleAbandonedWithoutNotice
    // above remain unconfigured: they are not symmetric pairs, so that argument does not reach them.
    KnowledgeStrengthened,
    KnowledgeWeakened,
    SpaceStrengthened,
    SpaceWeakened,
}
