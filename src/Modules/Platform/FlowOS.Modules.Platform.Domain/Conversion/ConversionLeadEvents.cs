using FlowOS.BuildingBlocks.Domain.Contact;

namespace FlowOS.Modules.Platform.Domain.Conversion;

// Raised when a public visitor leaves their contact via the locale-density conversion form (#2635).
// Carries the locale (City) it is keyed on, so the coverage-map expansion can react. Like every other
// aggregate event today it is appended but not yet dispatched (ADR-0015 / #2544 build the outbox path).
public sealed record ConversionLeadCaptured(ConversionLeadId LeadId, Email Email, string City, DateTimeOffset SubmittedAtUtc);
