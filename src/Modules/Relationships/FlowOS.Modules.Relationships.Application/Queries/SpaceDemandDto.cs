// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

// DEC-270 — demand for a space as groups of people, never as people: no student id, name or request id is on any row (INV-PRIV-003).
// A group exists in this result only when it holds AggregateDisclosure.MinimumGroupSize people or more.
public sealed record SpaceDemandDto(
    IReadOnlyList<SessionRequestDemandRow> SessionRequests,
    IReadOnlyList<DisciplineInterestRow> DisciplineInterest);

// «Запити на заняття» (D25-D1): open requests naming the space, by the weekday and hour of the requested window in the space's zone, and format.
// A request carries no discipline of its own (it is addressed to a teacher), so "what" is the time and the format.
public sealed record SessionRequestDemandRow(DayOfWeek Day, int Hour, SessionFormat Format, int People);

// «Інтерес до дисциплін» (D25-D1, Q1): any discipline the space's students declared, not only those the space teaches.
public sealed record DisciplineInterestRow(string Discipline, int People);
