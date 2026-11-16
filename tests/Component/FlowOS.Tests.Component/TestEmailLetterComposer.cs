using FlowOS.Modules.Notifications.Infrastructure.Email;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications.Letter;
using FlowOS.Web.Pricing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FlowOS.Tests.Component;

/// <summary>
/// A real <see cref="EmailLetterComposer"/> over the real `SharedResource` catalogue (#4124), shared by the
/// letter's own tests and by the two auth-mailer tests that now compose one.
/// </summary>
internal static class TestEmailLetterComposer
{
    internal const string BaseUrl = "https://app.flowos.test";
    internal const string ReplyToAddress = "hello@flowos.test";

    /// <param name="baseUrl">
    /// Null configures NEITHER `Account:BaseUrl` nor `Seo:BaseUrl`, which is the case where no letter can be
    /// built at all and the message goes out as the plain text it always was.
    /// </param>
    /// <param name="replyToAddress">
    /// Null is the DEFAULT deployment (#4142): no `Email:ReplyToAddress`, so no Reply-To header and the
    /// ВІДМОВА postscript must not ask for a reply.
    /// </param>
    /// <param name="merchant">
    /// Null is the DEFAULT deployment: no `Pricing:Merchant`, so the footer carries no requisite lines at all.
    /// </param>
    internal static EmailLetterComposer Create(
        string? baseUrl = BaseUrl, string? seoBaseUrl = null, string? replyToAddress = null, PricingMerchantOptions? merchant = null)
    {
        var settings = new Dictionary<string, string?>();
        if (baseUrl is not null)
            settings["Account:BaseUrl"] = baseUrl;
        if (seoBaseUrl is not null)
            settings["Seo:BaseUrl"] = seoBaseUrl;

        var factory = new ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            NullLoggerFactory.Instance);

        return new EmailLetterComposer(
            new StringLocalizer<SharedResource>(factory),
            Options.Create(new EmailOptions { ReplyToAddress = replyToAddress }),
            Options.Create(new PricingCatalogueOptions { Merchant = merchant ?? new PricingMerchantOptions() }),
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            NullLogger<EmailLetterComposer>.Instance);
    }
}
