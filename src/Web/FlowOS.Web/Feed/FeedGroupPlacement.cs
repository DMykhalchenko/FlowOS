// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// Where one feed group sits on the ring: its position is this record's index in the arranged list, and
// SectionId is the section it belongs to — null when it sits on the TOP ring in its own right
// (component-canon §6a-group, #4800).
//
// A placement is deliberately id-only. The layout is a fact about the RING, so it is decided from the
// set of cells that exist and nothing else; carrying the descriptor here would invite deciding it from
// something the actor will never see, which is the defect this type was introduced to close.
public readonly record struct FeedGroupPlacement(string Id, string? SectionId);
