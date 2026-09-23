// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

// DEC-057 — WHICH identity space a TrustSubjectRef names: a platform actor (DEC-011) or a
// tenant-local surrogate minted for a CRM client with no linked platform account. Persisted as a
// STRING (see AttendanceDbContext), not by ordinal — same reasoning as PaymentClientKind /
// ConnectionOwnerKind: two values with no lifecycle ordering. New values go at the end regardless.
public enum TrustSubjectKind
{
    PlatformActor,
    TenantSurrogate,
}
