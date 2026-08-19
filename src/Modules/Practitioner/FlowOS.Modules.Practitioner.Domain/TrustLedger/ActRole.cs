// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// DEC-041 / act-and-presence §6–7 — the role a subject held in the originating act. A non-PII,
// forward-only attribute on TrustLedgerEntry that enables the per-role projection
// (trust-as-teacher ≠ trust-as-student) WITHOUT splitting the one-person-one-ledger aggregate.
public enum ActRole
{
    Host,
    Teacher,
    Student,
}
