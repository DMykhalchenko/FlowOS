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
    // config (DEC-024/DEC-027), never from the caller. Weakened*'s baseDelta is deliberately left
    // unconfigured pending a community-governance ruling on magnitude (#2723) — same precedent as
    // LateCancellation/NoShow above.
    KnowledgeStrengthened,
    KnowledgeWeakened,
    SpaceStrengthened,
    SpaceWeakened,
}
