// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Compliance.Domain.ValueObjects;

// Persisted by ORDINAL (AGENTS.md — Code Conventions): append-only, numbered explicitly, a value is
// renamed freely but never reordered or reinserted. ScheduleSlot is first because it is the first
// surface the control was designed against (#3111/#3128); Payment is the second (#6142).
public enum DisclosedSubjectKind
{
    ScheduleSlot = 0,
    Payment = 1,
}
