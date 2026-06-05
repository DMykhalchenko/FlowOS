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
}
