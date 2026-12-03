// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Web.Platform;

namespace FlowOS.Web.Memberships;

public sealed class DeletedBuyerGiftWordsOnActivated(IMembershipGiftRepository gifts, IActorAddressResolver accounts, EraseSettledGiftWordsHandler erase)
    : DeletedBuyerGiftWordsConsumer(gifts, accounts, erase)
{
    public override string EventType => typeof(MembershipGiftActivated).FullName!;
}
