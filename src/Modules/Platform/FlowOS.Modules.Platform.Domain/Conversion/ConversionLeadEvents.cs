// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;

namespace FlowOS.Modules.Platform.Domain.Conversion;

// Raised when a public visitor leaves their contact via the locale-density conversion form (#2635).
// Carries the locale (City) it is keyed on, so the coverage-map expansion can react.
//
// #3727 — carries Name/Discipline too, not just the dedupe key: until this, the event existed but had
// zero registered IOutboxEventHandler subscribers, so a lead was collected and never read by anyone
// (no screen, no export, no notification — the form's own copy promised "ми напишемо", and nobody could).
// Widening it here rather than making its one consumer re-fetch the lead by Id avoids a second read for
// data already in hand at the moment this is raised — safe because nothing has ever subscribed to the
// narrower shape.
public sealed record ConversionLeadCaptured(
    ConversionLeadId LeadId, string Name, Email Email, string City, string? Discipline, DateTimeOffset SubmittedAtUtc);
