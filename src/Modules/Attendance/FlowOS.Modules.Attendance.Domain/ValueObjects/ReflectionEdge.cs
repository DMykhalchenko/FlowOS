// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

// One still-open reflection edge for a participant: a present co-participant (Subject) the
// signaller may still appraise, with the nature-matched EdgeKind (= the Subject's role).
public readonly record struct ReflectionEdge(TrustSubjectRef Subject, ActRole EdgeKind);
