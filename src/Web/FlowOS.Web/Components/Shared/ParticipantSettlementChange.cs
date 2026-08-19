// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// <summary>
/// The host picked a settlement for one participant row (#3416). Carries the row rather than its id, so
/// the caller replaces the record it already holds instead of searching for it — the component owns no
/// list of its own.
/// </summary>
public sealed record ParticipantSettlementChange(FlowParticipant Participant, ParticipantSettlement Settlement);
