// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.LearningPaths.Domain.ValueObjects;

// DEC-146 (item 5 is DEC-154's) — WHO a learning plan belongs to: the studio (every plan that existed before #6304) or a
// teacher as a person (a platform actor, DEC-011 (only its InstructorAssignment part is DEC-031's)).
//
// Persisted to the DATABASE as a string, the SlotOwnerKind/BookingSubjectKind choice. The OUTBOX still
// serialises it by ORDINAL (DomainEventOutboxInterceptor passes no JsonSerializerOptions), so a new kind
// goes at the END.
public enum PlanOwnerKind
{
    Studio = 0,
    Practitioner = 1,
}
