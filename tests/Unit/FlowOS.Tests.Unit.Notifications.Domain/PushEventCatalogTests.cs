// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// D52-X25/X26 (#11364) — which matters push, to whom by relation to the event, and in which class.
public sealed class PushEventCatalogTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("booking.host_notified")]
    [InlineData("payment.host_received")]
    [InlineData("payment.host_refund_owed")]
    [InlineData("payment.host_over_settled")]
    [InlineData("booking.host_cancelled")]
    [InlineData("booking.host_seat_released")]
    [InlineData("attendance.host_registered_participant")]
    public void StudioSideMatters_PushToLeaderAndHost_NotToStudent(string key)
    {
        Assert.True(PushEventCatalog.ReceivesPush(key, EventRelation.Leads));
        Assert.True(PushEventCatalog.ReceivesPush(key, EventRelation.Hosts));
        Assert.False(PushEventCatalog.ReceivesPush(key, EventRelation.Attends));
    }

    [Fact]
    public void TheStudentsReminderAndTheLeadersReminder_AreTwoKeys_AndAHostWithoutLeadsGetsNone()
    {
        Assert.True(PushEventCatalog.ReceivesPush("booking.reminder.upcoming", EventRelation.Attends));
        Assert.False(PushEventCatalog.ReceivesPush("booking.reminder.upcoming", EventRelation.Leads));
        Assert.True(PushEventCatalog.ReceivesPush("booking.reminder.leader", EventRelation.Leads));
        Assert.False(PushEventCatalog.ReceivesPush("booking.reminder.leader", EventRelation.Attends));
        Assert.False(PushEventCatalog.ReceivesPush("booking.reminder.leader", EventRelation.Hosts));
    }

    [Fact]
    public void TheLeaderReminderIsNow_TheStudentOneIsDeadline()
    {
        Assert.Equal(UrgencyClass.Now, PushEventCatalog.Urgency("booking.reminder.leader", EventRelation.Leads, Now, Now.AddMinutes(15)));
        Assert.Equal(UrgencyClass.Deadline, PushEventCatalog.Urgency("booking.reminder.upcoming", EventRelation.Attends, Now, Now.AddHours(2)));
    }

    [Theory]
    [InlineData("booking.participant_cancelled", EventRelation.Attends)]
    [InlineData("class.cancelled_min_bookings", EventRelation.Leads)]
    [InlineData("class.low_attendance", EventRelation.Leads)]
    [InlineData("class.low_attendance", EventRelation.Hosts)]
    public void BothCancellationCauses_AreOneType_DeadlineWithin24h_InfoOtherwise(string key, EventRelation relation)
    {
        Assert.Equal(PushEventType.Cancellation, PushEventCatalog.TypeOf(key));
        Assert.Equal(UrgencyClass.Deadline, PushEventCatalog.Urgency(key, relation, Now, Now.AddHours(23)));
        Assert.Equal(UrgencyClass.Info, PushEventCatalog.Urgency(key, relation, Now, Now.AddHours(48)));
    }

    [Theory]
    [InlineData("attendance.participant_added_after_close")]
    [InlineData("attendance.participant_removed_after_close")]
    public void ARosterCorrectionAfterClose_GoesToTheAffectedParticipant(string key)
    {
        Assert.True(PushEventCatalog.ReceivesPush(key, EventRelation.Attends));
        Assert.False(PushEventCatalog.ReceivesPush(key, EventRelation.Leads));
    }

    [Fact]
    public void ClassChanges_ReachEveryRelation()
    {
        foreach (var relation in Enum.GetValues<EventRelation>())
            Assert.True(PushEventCatalog.ReceivesPush("booking.class_new_time", relation));
    }

    [Fact]
    public void StudentPayment_PushesOnlyTheReminderAndTheOneAbandonedCheckoutReminder()
    {
        Assert.True(PushEventCatalog.ReceivesPush("payment.client_payment_reminder", EventRelation.Attends));
        Assert.True(PushEventCatalog.ReceivesPush("payment.client_checkout_abandoned", EventRelation.Attends));
        Assert.False(PushEventCatalog.IsPushed("payment.client_checkout_abandoned_final"));
    }

    [Theory]
    [InlineData("attendance.class.closed")]
    [InlineData("attendance.host_visit_not_drawn")]
    [InlineData("some.unregistered.key")]
    public void ANeverPushedOrUnknownKey_IsInfoForEveryRelation(string key)
    {
        Assert.False(PushEventCatalog.IsPushed(key));
        foreach (var relation in Enum.GetValues<EventRelation>())
            Assert.Equal(UrgencyClass.Info, PushEventCatalog.Urgency(key, relation, Now, Now.AddMinutes(5)));
    }

    [Fact]
    public void APersonWithTwoRelations_GetsOneNotification_InTheStrongerRelation()
    {
        var recipients = PushEventCatalog.Recipients("booking.host_notified",
        [
            ("actor:a", EventRelation.Hosts),
            ("actor:a", EventRelation.Leads),
            ("actor:b", EventRelation.Hosts),
            ("actor:c", EventRelation.Attends),
        ]);

        Assert.Equal(2, recipients.Count);
        Assert.Equal(EventRelation.Leads, recipients.Single(r => r.RecipientRef == "actor:a").Relation);
        Assert.Equal(EventRelation.Hosts, recipients.Single(r => r.RecipientRef == "actor:b").Relation);
    }

    [Fact]
    public void EveryPushedKey_IsClassifiedInTheTaxonomy()
    {
        foreach (var key in PushEventCatalog.PushedKeys)
            Assert.True(NotificationTaxonomy.IsRegistered(key), key);
    }

    // The correction of a CLOSED class has no class start to measure from: it is pushed whatever the time, so it must not be a type whose class depends on one.
    [Theory]
    [InlineData("attendance.participant_added_after_close")]
    [InlineData("attendance.participant_removed_after_close")]
    public void ARosterCorrectionOfAClosedClass_IsDeadline_WithNoClassStart(string key)
        => Assert.Equal(UrgencyClass.Deadline, PushEventCatalog.Urgency(key, EventRelation.Attends, Now, classStartsAt: null));

}

// The page of switches (#11364 layer 6) must be able to mute everything the product pushes, and name nothing it does not push.
public sealed class PushSettingsCatalogTests
{
    [Fact]
    public void EveryPushedKey_StandsUnderSomeRow_SoItCanBeSwitchedOff()
    {
        var covered = PushSettingsCatalog.Rows.SelectMany(r => r.TemplateKeys).ToHashSet(StringComparer.Ordinal);

        Assert.DoesNotContain(PushEventCatalog.PushedKeys, k => !covered.Contains(k));
    }

    [Fact]
    public void EveryRowKey_IsPushedOrIsAConversationKey()
    {
        var keys = PushSettingsCatalog.Rows.Where(r => r.Group != PushSettingsGroup.Conversations).SelectMany(r => r.TemplateKeys);

        Assert.DoesNotContain(keys, k => !PushEventCatalog.IsPushed(k));
    }

    [Fact]
    public void RowIds_AreUnique_AndEveryRowHasKeys()
    {
        Assert.Equal(PushSettingsCatalog.Rows.Count, PushSettingsCatalog.Rows.Select(r => r.Id).Distinct().Count());
        Assert.All(PushSettingsCatalog.Rows, r => Assert.NotEmpty(r.TemplateKeys));
    }

    // Board NotifTypesSeek: «Заняття, які ви шукали» stands after «Оплата» in «Я вчуся».
    [Fact]
    public void TheSeekRow_StandsAfterThePaymentRow_InTheLearnGroup()
    {
        var ids = PushSettingsCatalog.Rows.Where(r => r.Group == PushSettingsGroup.Learn).Select(r => r.Id).ToList();

        Assert.Equal(["learn.reminder", "learn.changes", "learn.cancellation", "learn.payment", "learn.seekMatch"], ids);
    }

    // Board NotifTypesSpaceSeek (D52-X63d): «Запити просторів» is the first row of «Я веду».
    [Fact]
    public void TheSpaceSeekRow_IsFirstInTheLeadGroup_AndHoldsItsOwnKey()
    {
        var lead = PushSettingsCatalog.Rows.Where(r => r.Group == PushSettingsGroup.Lead).ToList();

        Assert.Equal("lead.spaceSeek", lead[0].Id);
        Assert.Equal([PushSettingsCatalog.SpaceSeekKey], lead[0].TemplateKeys);
        Assert.True(PushEventCatalog.IsPushed(PushSettingsCatalog.SpaceSeekKey));
    }

    // Board NotifTypesHallSeek (D52-X63s): «Зали, які ви шукали» holds the match AND the host's offer in one switch, and both are pushed to the person who asked.
    [Fact]
    public void TheHallSeekRow_HoldsTheMatchAndTheOffer_AndBothArePushedToTheLeader()
    {
        var row = PushSettingsCatalog.Rows.Single(r => r.Group == PushSettingsGroup.Lead && PushSettingsCatalog.IsHallSeek(r));

        Assert.Equal([PushSettingsCatalog.HallSeekKey, PushSettingsCatalog.HallSeekOfferKey], row.TemplateKeys);
        Assert.True(PushSettingsCatalog.HoldsEmailAndTelegram(row));
        foreach (var key in row.TemplateKeys)
        {
            Assert.True(PushEventCatalog.IsPushed(key));
            Assert.True(NotificationTaxonomy.IsRegistered(key));
        }
    }

    [Fact]
    public void TheLeadersReminder_IsItsOwnKey_ApartFromTheStudents()
    {
        var student = PushSettingsCatalog.Rows.Single(r => r.Id == "learn.reminder");
        var leader = PushSettingsCatalog.Rows.Single(r => r.Id == "lead.reminder");

        Assert.Empty(student.TemplateKeys.Intersect(leader.TemplateKeys));
    }

    [Fact]
    public void ARosterNoticeToTheParticipant_IsSwitchedByTheChangesRow()
    {
        var changes = PushSettingsCatalog.Rows.Single(r => r.Id == "learn.changes");

        Assert.Contains("attendance.participant_added_after_close", changes.TemplateKeys);
        Assert.Contains("attendance.participant_removed_after_close", changes.TemplateKeys);
    }
}
