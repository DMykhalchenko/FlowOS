namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// DEC-022: a participant in a trust act is referenced by an opaque, PII-free id — never a value
// that code may assume joins to a person row. Introduced minimally here (D3); the opacity contract
// and entry persistence (DEC-029 A identity-wrapping) are completed in #1096.
public readonly record struct TrustSubjectRef(Guid Value);
