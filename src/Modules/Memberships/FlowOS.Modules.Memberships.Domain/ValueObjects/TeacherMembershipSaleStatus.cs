// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

// #12666 — persisted as a string, so a value may be added anywhere; the numbers are written out all the same.
public enum TeacherMembershipSaleStatus
{
    AwaitingPayment = 0,
    Paid = 1,
    Cancelled = 2,
}
