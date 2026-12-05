// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// One class of a match notice (#12147 layer 15): the request it answers, the offer (a series, or a single class) and the date «Записатися» opens.
public sealed record SeekNoticeItem(SessionInterestRequestId Request, Guid Offer, Guid SlotId);
