using FlowOS.Modules.Notifications.Domain.Taxonomy;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// #2859 — the taxonomy is the single source of truth the preference matrix, quiet hours and digest all
// read. These tests pin the two acceptance invariants: every REGISTERED key resolves to a Category +
// Priority, and the opt-out/opt-in policy is DERIVED from the category (Transactional non-opt-outable,
// Marketing opt-in-only) — never re-decided per feature.
public sealed class NotificationTaxonomyTests
{
    [Fact]
    public void EveryRegisteredKey_ResolvesToAClassification()
    {
        Assert.NotEmpty(NotificationTaxonomy.RegisteredKeys);

        foreach (var key in NotificationTaxonomy.RegisteredKeys)
        {
            Assert.True(NotificationTaxonomy.IsRegistered(key));
            var classification = NotificationTaxonomy.Classify(key);
            // A resolved classification always names a real category and priority (never the defaulted 0).
            Assert.True(Enum.IsDefined(classification.Category));
            Assert.True(Enum.IsDefined(classification.Priority));
        }
    }

    [Theory]
    [InlineData("booking.confirmed")]
    [InlineData("collaboration.invited")]
    [InlineData("telegram.waitlist.promoted")]
    public void TheThreeSentToday_AreRegisteredAsTransactional(string templateKey)
    {
        Assert.True(NotificationTaxonomy.IsRegistered(templateKey));
        var classification = NotificationTaxonomy.Classify(templateKey);
        Assert.Equal(NotificationCategory.Transactional, classification.Category);
    }

    [Fact]
    public void TransactionalTypes_AreNotOptOutable_AndNotOptInOnly()
    {
        var classification = NotificationTaxonomy.Classify("booking.confirmed");
        Assert.Equal(NotificationCategory.Transactional, classification.Category);
        Assert.False(classification.IsOptOutable);
        Assert.False(classification.IsOptInOnly);
    }

    [Fact]
    public void MarketingTypes_AreOptInOnly_AndOptOutable()
    {
        var marketing = new NotificationClassification(NotificationCategory.Marketing, NotificationPriority.Low);
        Assert.True(marketing.IsOptInOnly);
        Assert.True(marketing.IsOptOutable);
    }

    [Fact]
    public void OperationalTypes_AreOptOutable_ButNotOptInOnly()
    {
        var operational = new NotificationClassification(NotificationCategory.Operational, NotificationPriority.Normal);
        Assert.True(operational.IsOptOutable);
        Assert.False(operational.IsOptInOnly);
    }

    [Fact]
    public void AnUnregisteredKey_FallsBackToOperationalNormal_PreservingTodaysDeliveredOptOutableBehaviour()
    {
        Assert.False(NotificationTaxonomy.IsRegistered("marketing.summer_sale"));

        var classification = NotificationTaxonomy.Classify("marketing.summer_sale");

        Assert.Equal(NotificationCategory.Operational, classification.Category);
        Assert.Equal(NotificationPriority.Normal, classification.Priority);
        Assert.True(classification.IsOptOutable);   // delivered + can be turned off — exactly today's behaviour
        Assert.False(classification.IsOptInOnly);   // never silently opt-in-only (which would suppress it)
    }
}
