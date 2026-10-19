// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

// Persisted as a string (the EnrollmentSubjectKind precedent), so the order carries no meaning.
public enum GamificationSubjectKind
{
    Client,
    PlatformActor,
}
