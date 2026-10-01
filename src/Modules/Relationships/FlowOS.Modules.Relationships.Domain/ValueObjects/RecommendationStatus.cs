// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// Append-only, numbers written out (the persistence slice #6776 decides string vs ordinal). There is deliberately no
// "acted on": a recommendation never touches StudioCollaboration, so nothing in this aggregate can observe the
// recipient inviting — Superseded is how it learns the pair is working together by ANY route.
public enum RecommendationStatus
{
    Open = 0,
    Dismissed = 1,
    Expired = 2,
    Superseded = 3,
}
