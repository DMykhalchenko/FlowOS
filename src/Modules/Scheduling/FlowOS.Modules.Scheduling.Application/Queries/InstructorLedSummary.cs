// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #7443 — the classes an instructor has not yet finished leading, and the disciplines they are in (first appearance order).
public sealed record InstructorLedSummary(StudioInstructorId InstructorId, int FutureClasses, IReadOnlyList<string> Disciplines);
