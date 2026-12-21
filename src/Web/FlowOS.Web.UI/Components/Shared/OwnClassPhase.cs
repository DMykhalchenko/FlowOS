// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// #11584 (boards EventOwnerSoloDraft / Cancelled / Past, D52-X43) — where the teacher's own class that has no studio stands, as the owner view draws it.
public enum OwnClassPhase
{
    Live,
    Draft,
    Cancelled,
    Finished,
}
