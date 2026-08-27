// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// Mirrors Attendance.Domain.ValueObjects.ActRole's Teacher/Host split, defined locally to avoid a
// cross-module reference (AGENTS.md — no module references another module's internals). Deliberately
// has no Student member: on a TeacherClientAct, the acting side is always Teacher or Host and the
// client side is always implicit (INV-REL-006 — DEC-097).
public enum TeacherClientActRole { Teacher, Host }
