// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

// #4385 — an occurrence-wide eligible ledger edge not yet composed into TrustLedger.AppendActEntry.
// Distinct from ReflectionEdge (self-scoped, subjective TrustSignalIssued sentiment): this is the
// automatic AttendanceConfirmed append every present pair earns, independent of who is asking.
public readonly record struct PendingLedgerEdge(TrustSubjectRef From, TrustSubjectRef To, ActRole EdgeKind);
