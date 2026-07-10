namespace FlowOS.Modules.Platform.Domain.Privacy;

// Only Requested exists for now — fulfillment (Completed/Rejected) and self-service
// Cancelled are out of scope for this slice (#2144); the string-backed column keeps
// adding them later an additive, migration-cheap change.
public enum PrivacyRequestStatus
{
    Requested,
}
