// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.CRM.Domain.ValueObjects;

// Expiry is deliberately NOT a status. A status is something that happened; expiry is something that
// merely became true while nobody was looking, and storing it as state would mean a background job has to
// keep the table honest — one more moving part that can stop moving. `IsExpired(now)` asks the clock.
public enum ClientInvitationStatus
{
    Pending = 0,
    Accepted = 1,
    Revoked = 2,
}
