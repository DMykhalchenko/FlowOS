// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.GoogleCalendar;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4433) — the anti-corruption return shape for Pattern B pull sync
// (docs/architecture/domain/integrations/google-calendar-blueprint.md's Privacy invariants). Same
// data-minimization boundary as GoogleCalendarEventPayload, in reverse: only start/end may cross this
// boundary back into FlowOS. No title, description, attendee, or location field exists on this type.
public readonly record struct GoogleCalendarBusyBlock(DateTimeOffset Start, DateTimeOffset End);
