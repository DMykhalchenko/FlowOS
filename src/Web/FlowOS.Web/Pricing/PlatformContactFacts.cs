// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application;
using FlowOS.Web.SEO;

namespace FlowOS.Web.Pricing;

/// <summary>
/// The platform's own contact facts, in ONE place: what <c>/contacts</c> shows and what the landing's <c>Organization.contactPoint</c> says (DEC-413 item 8, owner 16.11: «они есть на сайте»). Both read these, so a channel
/// added, changed or removed in the options changes the page and the markup together.
/// </summary>
internal static class PlatformContactFacts
{
    // The support bot IS the platform bot (ADR-0005, one FlowOS-operated instance), so an operator who has configured it once must not have to name it a second time under Pricing:Merchant to get the row.
    internal static string? SupportBot(PricingMerchantOptions merchant, PlatformTelegramBotOptions platformBot) =>
        !string.IsNullOrWhiteSpace(merchant.SupportBot) ? merchant.SupportBot : platformBot.BotUsername;

    internal static string BotUrl(string bot) =>
        bot.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? bot : $"https://t.me/{bot.TrimStart('@')}";

    internal static JsonLdSchemas.OrganizationContact? ForMarkup(PricingMerchantOptions merchant, PlatformTelegramBotOptions platformBot)
    {
        var bot = SupportBot(merchant, platformBot);
        return new JsonLdSchemas.OrganizationContact(
            string.IsNullOrWhiteSpace(merchant.Email) ? null : merchant.Email,
            string.IsNullOrWhiteSpace(merchant.Phone) ? null : merchant.Phone,
            string.IsNullOrWhiteSpace(bot) ? null : BotUrl(bot));
    }
}
