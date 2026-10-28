// SPDX-License-Identifier: Apache-2.0

namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-229 item 3 (#7345) — one segment of a class: what is practised, who leads it, how long it lasts. Order is the
// part's place in the class (0-based, contiguous); the parts of a slot add up to its TimeRange. A value object, not an
// entity: it has no identity of its own and is replaced with the whole list. Persisted as one jsonb list on the slot.
public readonly record struct SlotPart(int Order, string Discipline, StudioInstructorId? LeaderId, int Minutes);
