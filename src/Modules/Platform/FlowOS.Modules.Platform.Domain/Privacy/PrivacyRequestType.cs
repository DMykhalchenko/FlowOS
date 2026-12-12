// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Privacy;

// APPEND-ONLY, and the numbers are written out because this enum is persisted by ORDINAL — twice over.
//
// Its sibling PrivacyRequestStatus is stored as a STRING and says so, which is exactly why this file has
// to say the opposite out loud rather than leave the next author to assume the module is uniform.
//
// Where the ordinal lands: PrivacyRequest.RequestType in the database, and — since #3883 — inside every
// privacy event's outbox payload, which DomainEventOutboxInterceptor serializes with default
// JsonSerializerOptions (enums as numbers). An undrained or replayed row therefore carries a bare number
// that a consumer reads back positionally.
//
// So inserting a value — Rectification between the two below, say — would not merely renumber a column:
// it would silently relabel privacy requests already recorded, and hand an in-flight event to a handler
// that then tells someone their DELETION was an export. Add at the END, keep the numbers. Renaming is
// free; reordering is not (AGENTS.md → Code Conventions).
public enum PrivacyRequestType
{
    DataExport = 0,
    AccountDeletion = 1,

    // DEC-303 item 1 (#10541): «виправлення» — the person asks for a correction, today of the name that stands in the history. Appended, never inserted.
    DataCorrection = 2,
}
