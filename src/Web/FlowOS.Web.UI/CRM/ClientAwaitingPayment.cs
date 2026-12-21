// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.CRM;

// What a person still owes the studio for their bookings (#8286, DEC-277 D27-S7, D25-W1): how many unpaid bookings and the sum.
// «чекає 250 ₴» — never «борг» (D25-W1). A person owing nothing has NO entry; the table draws no zero.
public sealed record ClientAwaitingPayment(int Bookings, long Kopecks);
