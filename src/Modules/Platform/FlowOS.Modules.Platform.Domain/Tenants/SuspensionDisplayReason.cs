// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Tenants;

// DEC-296 K-T2 — the reason the OWNER of a suspended space is shown. A closed set on purpose: the operator's
// free text (Tenant.Suspend's `reason`) is for the operator and the audit trail, and the only way a cause
// reaches the owner is a value someone chose from this list, so no free text can leak by construction.
// Persisted as a string, so a value may be added anywhere without relabelling stored rows.
public enum SuspensionDisplayReason
{
    NotSpecified,
    TariffUnpaid
}
