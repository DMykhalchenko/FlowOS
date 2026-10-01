// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// Stored by NAME (#6776) — and the partial unique index filters on those names, so a rename is a migration. Append-only, numbers written out. There is deliberately no
// "acted on": a recommendation never touches StudioCollaboration, so nothing in this aggregate can observe the
// recipient inviting — Superseded is how it learns the pair is working together by ANY route.
public enum RecommendationStatus
{
    Open = 0,
    Dismissed = 1,
    Expired = 2,
    Superseded = 3,
}
