// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

// #13818 (DEC-455) — the discount the next order of this client takes, and what the class costs with it.
public readonly record struct CouponOffer(int Percent, long PriceKopecks);
