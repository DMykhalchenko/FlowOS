// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Platform.Application.Merges;

// #5975, action A / DEC-137. The caller (Web-layer UsersAdminClient) has already re-resolved the pair from
// the live duplicate report and determined which account is phone-keyed — this command carries the
// resolved candidates, not a value to look up, because "who is the survivor" is DEC-116 (ruling 3 is DEC-117's)'s rule (the phone
// key), not a fact only this module's data can answer alone once emptiness and practitioner-profile
// conflicts (Web-layer-composed cross-module reads) are already known to the caller.
public sealed record MergeAccountsCommand(
    OperatorContext Operator, Guid SurvivorAccountId, Guid RetiredAccountId, string Reason);

// The Platform-local step (this handler's own transaction) has committed by the time this is returned —
// whether the WHOLE merge (including the sibling modules' own outbox-driven steps, #6090-6095) has
// finished is not this module's to know (no module reaches into another's DbContext), so the Web-layer
// caller composes the operator-facing "completed" vs "in progress" wording from the duplicate report's
// own re-read, not from this result (spec → *Repair actions* → *After the action*).
public sealed record MergeAccountsResult(Guid MergeId);
