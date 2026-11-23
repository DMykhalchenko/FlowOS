// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

// #11289 — the declared disciplines is carried in memory only: `Disciplines` is [JsonIgnore], so the outbox payload (a log with no retention, never edited) names THAT the disciplines was set and not what it is. It was the
// only copy outside the profile row that erasing the account could not reach (PlatformAccountErasureHandler erases the row and exports it, never the log); no subscriber reads these events,
// and a profile's own data is read from the profile. Same design as BookingStudentNoteSet.
public sealed record StudentDisciplinePreferencesSet(
    PlatformActorId ActorId,
    StudentProfileId ProfileId,
    [property: JsonIgnore] IReadOnlyList<string> Disciplines,
    DateTimeOffset OccurredAt);
