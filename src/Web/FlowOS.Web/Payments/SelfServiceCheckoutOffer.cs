// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Payments;

// #6336 — what a door with no checkout page of its own hands the payer: the provider's hosted checkout as a
// plain link. `Required` is the studio's prepay policy (OnlineRequired); false is an offered choice.
public sealed record SelfServiceCheckoutOffer(string CheckoutUrl, bool Required);
