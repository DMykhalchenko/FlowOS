// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

/// <summary>The hint under a class that has just ended (DEC-452, D52-K24, #13678): the ended class as its feed row, and the date of the same series it offers.</summary>
public sealed record WaiterHint(FeedEventItemDto Ended, Guid OfferSlotId, DateTimeOffset OfferStartUtc, FlowWaiterTone Tone);
