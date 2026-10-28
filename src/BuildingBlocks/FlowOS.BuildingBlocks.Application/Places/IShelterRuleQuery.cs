// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Places;

// What a space has decided to do with a class when an air alarm sounds (D16-S4 «Під час тривоги», DEC-359), callable from any module without
// referencing Platform. The rule stays where the space declares it (the shelter amenity of its place); this is a read of it, never a second store.
// Persisted by NAME in Platform, so a value is only ever appended there; this copy follows it.
public enum ShelterRuleOutcome
{
    PauseAndShelter = 1,
    ContinueOnSite = 2,
    Cancel = 3,
}

// TransferAfterMinutes is the wait after which a paused class is moved instead; it exists only for PauseAndShelter and is null for the others.
public sealed record ShelterRule(ShelterRuleOutcome Outcome, int? TransferAfterMinutes);

public interface IShelterRuleQuery
{
    // The rule of this STUDIO's place, or null when it declared no shelter (the caller then runs by DefaultRule).
    Task<ShelterRule?> FindAsync(TenantId tenant, CancellationToken cancellationToken);

    // The rule of everyone who set none of their own — a studio that declared no shelter, and a class with no studio: «Пауза й укриття», 45 minutes (owner 2026-10-28).
    ShelterRule DefaultRule { get; }
}
