using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2326 — /practitioner/payments' pending-payment queue folds into the practitioner Стрічка's new
// «Оплати» feed group; each pending payment is now a feed item with «Прийняти» (Accept) as its
// next-move action (PaymentsFeedSourceTests / FeedPagePaymentsTests). This route survives only as a
// deep-link fallback.
public sealed class PaymentsPageTests : FlowOSTestContext
{
    [Fact]
    public void PaymentsPage_RedirectsToFeedPaymentsGroup()
    {
        var cut = Render<PaymentsPage>();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith($"/me/feed?group={FeedGroupPolicy.PaymentsId}", nav.Uri);
    }
}
