// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications.ActionItems;

// #8142 — the money a class's open action items stand for: how many bookings still owe and how much, how many refunds are owed and how much.
// The item says THAT something is owed (and the deadline); the sum lives in Payments, so it is composed here, in the Web layer — one read per
// open item, in one scope, only while the item is open (D14-H8, DEC-370). Only items held by a space carry a tenant, which is the space the sum is read in.
public sealed record ClassMoney(int UnpaidCount, long UnpaidKopecks, int RefundCount, long RefundKopecks);
