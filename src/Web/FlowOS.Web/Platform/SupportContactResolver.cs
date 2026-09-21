// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Localization;
using FlowOS.Web.Pricing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Platform;

// DEC-141 §9 — ONE place says what «contact support» means, because the lock message to the person's inbox
// and the sentence on the sign-in page must quote the same thing: two resolvers would drift, and a locked
// person would be sent to one address by a letter and another by a screen.
//
// The email /contacts publishes; where none is configured, a pointer to that page (anonymous, so a locked
// person can open it); with no origin configured either, the page by name.
internal sealed class SupportContactResolver(IOptions<PricingCatalogueOptions> catalogue, IConfiguration configuration)
{
    public string Sentence(IStringLocalizer<PublicResource> localizer)
    {
        var address = catalogue.Value.Merchant.Email;
        if (!string.IsNullOrWhiteSpace(address))
            return localizer["Notify.Contact", address].Value;

        var origin = configuration["Account:BaseUrl"] ?? configuration["Seo:BaseUrl"];
        return string.IsNullOrWhiteSpace(origin)
            ? localizer["Notify.Contact.Bare"].Value
            : localizer["Notify.Contact", $"{origin.TrimEnd('/')}/contacts"].Value;
    }
}
