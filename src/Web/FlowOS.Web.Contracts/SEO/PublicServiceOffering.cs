// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.SEO;

/// <summary>
/// One offered class as the structured data sees it: the title a visitor reads and the price they pay,
/// taken straight off the same public projection the card renders from (#3963) — not a second count.
/// <paramref name="PriceKopecks"/> follows <c>PublicClassSlot</c>: null and 0 are one state, "no money is
/// required", which the card writes as «Безкоштовно» and the markup writes as a zero-priced Offer.
/// </summary>
internal readonly record struct PublicServiceOffering(string Title, long? PriceKopecks);
