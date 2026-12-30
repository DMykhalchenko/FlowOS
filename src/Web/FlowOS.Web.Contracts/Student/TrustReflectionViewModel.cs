// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Student;

/// <summary>The closing form of one class (#3144): the recap, the presence question (#3155) and the person's own trust edges.</summary>
public sealed record TrustReflectionViewModel(
    Guid OccurrenceId,
    string Discipline,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    string TeacherName,
    int Attendees,
    IReadOnlyList<ReflectionEdgeView> Edges,
    ClosingPresence Presence);
