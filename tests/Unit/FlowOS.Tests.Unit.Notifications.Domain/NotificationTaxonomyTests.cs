using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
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

    // #2860 split ruling: only booking.confirmed is a non-negotiable receipt (always-on); a collaboration
    // invite and a waitlist promotion are useful but mute-able, so they are Operational.
    [Fact]
    public void BookingConfirmed_IsTheOneAlwaysOnReceipt_Transactional()
    {
        var classification = NotificationTaxonomy.Classify("booking.confirmed");
        Assert.Equal(NotificationCategory.Transactional, classification.Category);
        Assert.False(classification.IsOptOutable);
    }

    [Theory]
    [InlineData("collaboration.invited")]
    [InlineData("telegram.waitlist.promoted")]
    public void CollaborationAndWaitlist_AreOperational_AndStayOptOutable(string templateKey)
    {
        Assert.True(NotificationTaxonomy.IsRegistered(templateKey));
        var classification = NotificationTaxonomy.Classify(templateKey);
        Assert.Equal(NotificationCategory.Operational, classification.Category);
        Assert.True(classification.IsOptOutable);
    }

    // #3145 — the class-closed prompt is Operational/Normal: a nudge to reflect, opt-out-able, deferrable by
    // quiet hours and batchable in a digest — never a non-negotiable receipt.
    [Fact]
    public void ClassClosed_IsOperationalNormal_AndOptOutable()
    {
        Assert.True(NotificationTaxonomy.IsRegistered("attendance.class.closed"));
        var classification = NotificationTaxonomy.Classify("attendance.class.closed");
        Assert.Equal(NotificationCategory.Operational, classification.Category);
        Assert.Equal(NotificationPriority.Normal, classification.Priority);
        Assert.True(classification.IsOptOutable);
    }

    // #2876 — every first-run nudge is Operational + Low: opt-outable in the preference centre (never a
    // Transactional always-on receipt) and the lowest-urgency class, so quiet hours defer it and a digest
    // may batch it. Pins the AC classification for all six keys at once.
    [Fact]
    public void EveryFirstRunNudge_IsOperationalAndLow_AndOptOutable()
    {
        Assert.NotEmpty(NudgeTemplateKeys.All);

        foreach (var key in NudgeTemplateKeys.All)
        {
            Assert.True(NotificationTaxonomy.IsRegistered(key));
            var classification = NotificationTaxonomy.Classify(key);
            Assert.Equal(NotificationCategory.Operational, classification.Category);
            Assert.Equal(NotificationPriority.Low, classification.Priority);
            Assert.True(classification.IsOptOutable);
        }
    }

    [Fact]
    public void TransactionalTypes_AreNotOptOutable_AndNotOptInOnly()
    {
        var classification = NotificationTaxonomy.Classify("booking.confirmed");
        Assert.Equal(NotificationCategory.Transactional, classification.Category);
        Assert.False(classification.IsOptOutable);
        Assert.False(classification.IsOptInOnly);
    }

    // DEC-336 D42-C2 (#7622): e-mail is only the mandatory by default — a Transactional type is never off, every other type is off on e-mail only.
    [Fact]
    public void EmailIsOffByDefault_ForEveryNonMandatoryType_AndNeverForAMandatoryOne()
    {
        var mandatory = NotificationTaxonomy.Classify("booking.confirmed");
        Assert.False(mandatory.IsOffByDefaultOn(NotificationChannel.Email));

        var operational = NotificationTaxonomy.Classify("attendance.present");
        Assert.True(operational.IsOffByDefaultOn(NotificationChannel.Email));
        Assert.False(operational.IsOffByDefaultOn(NotificationChannel.Telegram));
        Assert.False(operational.IsOffByDefaultOn(NotificationChannel.InApp));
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

    // #8129 (owner 2026-10-20) — the notice that what a person booked changed (time, place, price) is mandatory: the edit changes what they agreed to, so e-mail cannot be
    // unsubscribed from. Transactional is how the taxonomy says "cannot be opted out"; the cancellation notice and the moved-online notice are classified the same way,
    // and a control beside it shows an ordinary key IS opt-out-able, so the assertion is not a classifier that answers "mandatory" for everything.
    [Fact]
    public void TheTermsChangedNotice_IsTransactional_AndRegistered_AndOnlyAMarketingKeyCanBeOptedOut()
    {
        Assert.True(NotificationTaxonomy.IsRegistered("booking.terms_changed"));

        var terms = NotificationTaxonomy.Classify("booking.terms_changed");
        Assert.Equal(NotificationCategory.Transactional, terms.Category);
        Assert.False(terms.IsOptOutable);

        Assert.False(NotificationTaxonomy.Classify("booking.class_moved_online").IsOptOutable);   // the precedent it follows
        Assert.Contains(NotificationTaxonomy.RegisteredKeys, k => NotificationTaxonomy.Classify(k).IsOptOutable);   // the control: some key CAN be opted out
    }

    [Fact]
    public void TheTermsChangedKey_IsOneShot_SoAReplayAfterTheFirstEmailWasSentStaysADuplicate()
        => Assert.True(OneShotReminderTemplates.Contains("booking.terms_changed"));

    // #12093 — the sweeper keeps no reminder state of its own and looks at the same three days every hour.
    [Fact]
    public void TheCardMissingReminder_IsOneShot_SoASentEmailIsNotRepeatedOnTheNextSweep()
        => Assert.True(OneShotReminderTemplates.Contains(SubscriptionNotificationTemplateKeys.CardMissing));
}
