// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

// #12603 — persisted as a string, so a value may be added anywhere; the numbers are written out all the same.
public enum TeacherGiftOrderStatus
{
    AwaitingPayment = 0,
    Confirmed = 1,
    Cancelled = 2,
    Lapsed = 3,
}
