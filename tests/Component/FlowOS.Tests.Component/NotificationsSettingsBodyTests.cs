using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using System.Security.Claims;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Notifications;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Tests.Component;

// #2143 — self-service Сповіщення settings tab. "collaboration.invited" (#2325) is the only
// notification type wired end to end today, and only for the Teacher facet; every other role sees
// an honest empty state rather than the generic "under development" stub text.
public sealed class NotificationsSettingsBodyTests : FlowOSTestContext
{
    private readonly FakeNotificationsAdminClient _client = new();

    // The base FlowOSTestContext registers an always-succeeds IAuthorizationService — deliberately
    // lenient for unrelated AuthorizeView-gated components. This suite specifically proves the
    // Teacher-only row is hidden from non-teachers (#2723/#2741), so it needs the real evaluator
    // against the real policy, same substitution RolesSettingsBodyTests makes.
    public NotificationsSettingsBodyTests()
    {
        Services.AddSingleton<INotificationsAdminClient>(_client);
        Services.RemoveAll<IAuthorizationService>();
        Services.AddAuthorizationCore(options =>
        {
            options.AddPolicy(AuthorizationPolicies.Practitioner, p => p.RequireRole(FlowOSRoles.Teacher));
            // #3645 — the booking.host_notified row gates on FacetRoles.HoldsAsync(Host) too, which
            // resolves through this policy. Missing it made every HoldsAsync(Host) call in this suite
            // throw "No policy found" — caught nowhere, so it looked like an unrelated assertion failure
            // rather than the real cause.
            options.AddPolicy(AuthorizationPolicies.StudioStaff, p => p.RequireRole(FlowOSRoles.Host));
        });
        // #2861 — the body reads the browser timezone via JS in OnAfterRenderAsync; in loose mode the call
        // returns default (null) and the component keeps its loaded timezone, which is all these tests need.
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void AClientOfTheStudio_IsOfferedTheNotificationsThatAreActuallyDelivered()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);

        var labels = cut.Markup;
        Assert.Contains("Booking confirmed", labels);
        Assert.Contains("A seat freed up for you", labels);

        // #2860 — booking.confirmed is Transactional (mandatory, no switch); the waitlist promotion is Operational
        // (a live switch). Three switches in all: waitlist plus the two #5724 reminders (upcoming class, the
        // one payment-abandoned reminder, DEC-339).
        Assert.Equal(3, cut.FindAll(".ns-list:not(.ns-digest):not([data-push-list]) .asr [role=switch]").Count);
    }

    [Fact]
    // #2677 — THIS TEST USED TO ASSERT THE OPPOSITE, and it was right when it was written.
    //
    // It demanded the sentence «No channel can reach you yet», because none could: Telegram resolves a
    // recipient through a binding keyed to a CRM ClientId (staff are not clients of the studio), and Email —
    // the only channel that takes their actor ref — had no sender. #1967 built the sender. The sentence became
    // false, and a test that still demanded it would have DEFENDED the falsehood, exactly as the test it
    // replaced defended the dead switch.
    //
    // #2678 — AND THE SWITCH IS LIVE, so this test says the opposite of what it used to.
    //
    // It asserted a teacher had NO checkbox, and it was right to: the only switch on offer would have been
    // for `collaboration.invited`, whose preference is keyed by TENANT — and that notification is written
    // under the tenant of the studio INVITING them, one they have not met. There was no tenant to save it
    // under, so the switch would have applied to nothing. The preference is now keyed by the PERSON, so the
    // switch saves and the sender reads it. Asserting its ABSENCE now would defend the gap, which is the
    // third time this file has had to learn that lesson.
    public void ATeacher_GetsALiveSwitch()
    {
        var cut = RenderFor(teacher: true, isClient: false);

        // #3645 — a Teacher also holds a live switch for booking.host_notified now (they can be the
        // resolved instructor), so this asserts the collaboration.invited switch exists rather than
        // asserting it is the ONLY one.
        Assert.NotEmpty(cut.FindAll(".ns-more:not([data-channel-menu])"));
        Assert.DoesNotContain("No channel can reach you", cut.Markup);
    }

    [Fact]
    // The switch must be saved AGAINST THE PERSON and on the channel that delivers it — the two things
    // that were wrong before. A tenant-keyed write would land under a studio the sender never consults,
    // and a Telegram-channel write would configure a channel this notification is not sent on.
    public void ATeacherTogglingTheInvite_SavesItAgainstThePerson_OnEmail()
    {
        var actorId = Guid.NewGuid();

        var cut = RenderFor(teacher: true, isClient: false, actorId: actorId);
        ToggleChannel(cut, "Collaboration invites", NotificationChannel.Email, off: false);

        Assert.Equal(actorId, _client.LastPlatformSetActorId);
        Assert.Equal("collaboration.invited", _client.LastPlatformSetNotificationType);
        Assert.Equal(NotificationChannel.Email, _client.LastPlatformSetChannel);   // NOT Telegram
        Assert.True(_client.LastPlatformSetIsEnabled);

        // And it must NOT have gone down the tenant-scoped path — the one that has no tenant to use.
        Assert.Equal(Guid.Empty, _client.LastSetTenantId);
    }

    [Fact]
    // A person who is nobody's client and has no teacher facet receives nothing yet — so they get no
    // switches, and the honest note stays. This is what the empty state is now ABOUT, and it is the only
    // thing left that it claims.
    public void AStudentWithNoStudio_StillSeesNoSwitches()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: false);

        Assert.Empty(cut.FindAll(".ns-more:not([data-channel-menu])"));
    }

    [Fact]
    // #5603 — the static Email delivery row is gone: it duplicated the editable address already shown on
    // Безпека (FlowOS#5015). Nothing in this body renders as a plain "fact" AssistRow any more.
    public void TheEmailRow_NoLongerRenders()
    {
        var cut = RenderFor(teacher: true, isClient: false);

        Assert.Empty(cut.FindAll(".asr--fact"));
        Assert.DoesNotContain("someone@flowos.ua", cut.Markup);
    }

    [Fact]
    public void TogglingAPreference_WritesItWhereTheSenderWillLookForIt()
    {
        var actorId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        var cut = RenderFor(openTypes: true, teacher: false, isClient: true, actorId: actorId, tenantId: tenantId);
        // #2860 — the client's live toggle is the Operational waitlist row (booking.confirmed is always-on). It is
        // still the tenant-scoped Telegram write path this guards; the switch of the row writes every channel of it.
        TypeSwitch(cut, "A seat freed up for you").Click();

        // The tenant comes from the CLIENT ROW, not from a claim — a student has no tenant claim at all, which
        // is why this page used to be empty for them (#2659).
        cut.WaitForAssertion(() => Assert.Contains(_client.SetCalls, c =>
            c.TenantId == FakeCrm.TenantIdValue
            && c.RecipientId == $"client:{ClientId}"   // NOT actor:
            && c.Type == "telegram.waitlist.promoted"
            && c.Channel == NotificationChannel.Telegram   // NOT Email
            && !c.IsEnabled));
    }

    // #3645 — a Host holds the new booking.host_notified switch even though they are nobody's client and
    // hold no Teacher facet; before this, that combination saw no switches at all.
    [Fact]
    public void AHostWithNoTeacherFacet_StillGetsTheBookingHostNotifiedSwitch()
    {
        var cut = RenderFor(teacher: false, isClient: false, host: true);

        Assert.Contains("Someone booked your class", cut.Markup);
        Assert.NotEmpty(cut.FindAll(".ns-more:not([data-channel-menu])"));
    }

    // The mirror of the Host case: a Teacher — nobody's client either — gets the same switch, because the
    // resolved recipient of booking.host_notified can be either facet (#3645 domain decision).
    [Fact]
    public void ATeacherWithNoHostFacet_AlsoGetsTheBookingHostNotifiedSwitch()
    {
        var cut = RenderFor(teacher: true, isClient: false);

        Assert.Contains("Someone booked your class", cut.Markup);
    }

    // A person who is neither Host nor Teacher, and nobody's client, still sees nothing for this type —
    // the empty-state note stays honest for exactly the population it now describes.
    [Fact]
    public void NeitherHostNorTeacher_DoesNotSeeTheBookingHostNotifiedSwitch()
    {
        var cut = RenderFor(teacher: false, isClient: false, host: false);

        Assert.DoesNotContain("Someone booked your class", cut.Markup);
    }

    // #3871 — the cancellation half of the studio's picture. Two rows, because they are two preferences
    // over two template keys: a host may want to hear that someone LEFT while muting unpaid holds that
    // lapse on their own. Asserted on the visible labels rather than a row count, so the test names which
    // switches exist instead of how many.
    [Fact]
    public void AHost_GetsBothCancellationSwitches_AlongsideTheBookingOne()
    {
        var cut = RenderFor(teacher: false, isClient: false, host: true);

        Assert.Contains("Someone cancelled a booking on your class", cut.Markup);
        Assert.Contains("An unpaid hold on your class expired", cut.Markup);
    }

    // Same gate as the booking row: the recipient can be either facet, so a Teacher holds them too.
    [Fact]
    public void ATeacher_AlsoGetsBothCancellationSwitches()
    {
        var cut = RenderFor(teacher: true, isClient: false);

        Assert.Contains("Someone cancelled a booking on your class", cut.Markup);
        Assert.Contains("An unpaid hold on your class expired", cut.Markup);
    }

    // #3872 — the money leg, and the last row of epic #3647. ONE row for all four settlement rails (card,
    // Monobank, in-person terminal, hand-recorded cash): the host chooses whether to hear that money
    // arrived, not by which rail. A per-rail switch would let a studio mute cash and still be told about
    // cards — a partial picture that reads as a complete one.
    [Fact]
    public void AHost_GetsThePaymentReceivedSwitch()
    {
        var cut = RenderFor(teacher: false, isClient: false, host: true);

        Assert.Contains("A payment for your class arrived", cut.Markup);
    }

    // Same gate as every other host row: the resolved recipient can be either facet.
    [Fact]
    public void ATeacher_AlsoGetsThePaymentReceivedSwitch()
    {
        var cut = RenderFor(teacher: true, isClient: false);

        Assert.Contains("A payment for your class arrived", cut.Markup);
    }

    // The control the two above need: a person who can never be the recipient gets no row.
    [Fact]
    public void NeitherHostNorTeacher_DoesNotSeeThePaymentReceivedSwitch()
    {
        var cut = RenderFor(teacher: false, isClient: false, host: false);

        Assert.DoesNotContain("A payment for your class arrived", cut.Markup);
    }

    // The control the two tests above need to mean anything: a person who can never be the recipient gets
    // neither row. Without this, both would pass against a surface that shows every switch to everybody.
    [Fact]
    public void NeitherHostNorTeacher_SeesNeitherCancellationSwitch()
    {
        var cut = RenderFor(teacher: false, isClient: false, host: false);

        Assert.DoesNotContain("Someone cancelled a booking on your class", cut.Markup);
        Assert.DoesNotContain("An unpaid hold on your class expired", cut.Markup);
    }

    // #5724 — the gap this issue closes: UnclosedOccurrenceReminderSweeper (#5624) has classified both
    // keys Operational since it shipped, but no row ever offered the switch. Same gate as every other
    // host-addressed row: the resolved recipient can be either facet.
    [Fact]
    public void AHost_GetsBothOccurrenceNeedsClosingSwitches()
    {
        var cut = RenderFor(teacher: false, isClient: false, host: true);

        Assert.Contains("Class needs closing", cut.Markup);
        Assert.Contains("Class still needs closing", cut.Markup);
    }

    [Fact]
    public void ATeacher_AlsoGetsBothOccurrenceNeedsClosingSwitches()
    {
        var cut = RenderFor(teacher: true, isClient: false);

        Assert.Contains("Class needs closing", cut.Markup);
        Assert.Contains("Class still needs closing", cut.Markup);
    }

    [Fact]
    public void NeitherHostNorTeacher_SeesNeitherOccurrenceNeedsClosingSwitch()
    {
        var cut = RenderFor(teacher: false, isClient: false, host: false);

        Assert.DoesNotContain("Class needs closing", cut.Markup);
        Assert.DoesNotContain("Class still needs closing", cut.Markup);
    }

    // Email-only (no SecondaryChannel) — unlike the booking-host rows, UnclosedOccurrenceReminderSweeper
    // never sends this on Telegram, so toggling it off must write exactly one channel.
    [Fact]
    public void HostTogglingTheOccurrenceNeedsClosingSwitch_SavesItAgainstThePersonPlatformScoped_OnEmailOnly()
    {
        var actorId = Guid.NewGuid();

        var cut = RenderFor(teacher: false, isClient: false, host: true, actorId: actorId);
        ToggleChannel(cut, "Class needs closing", NotificationChannel.Email, off: false);

        var call = Assert.Single(_client.PlatformSetCalls, c => c.Type == "attendance.occurrence_needs_closing");
        Assert.Equal(actorId, call.ActorId);
        Assert.Equal(NotificationChannel.Email, call.Channel);
        Assert.True(call.IsEnabled);
        Assert.Equal(Guid.Empty, _client.LastSetTenantId);
    }

    // #5724 — the participant side of the same epic (#5623): a class the reader is booked on starts soon.
    [Fact]
    public void AClientOfTheStudio_GetsTheUpcomingClassReminderSwitch()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);

        Assert.Contains("Upcoming class", cut.Markup);
    }

    // #5724 — the checkout-abandoned reminder (#5625); DEC-339 left one of its two stages.
    [Fact]
    public void AClientOfTheStudio_GetsTheOnePaymentAbandonedSwitch()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);

        Assert.Contains("Your payment wasn't completed", cut.Markup);
        Assert.DoesNotContain("Your payment still isn't complete", cut.Markup);
    }

    // A person with no CRM client relationship anywhere is never the participant these three reminders are
    // about — same empty-state reasoning the existing rows already carry.
    [Fact]
    public void AStudentWithNoStudio_SeesNoneOfTheThreeParticipantReminderSwitches()
    {
        var cut = RenderFor(teacher: false, isClient: false);

        Assert.DoesNotContain("Upcoming class", cut.Markup);
        Assert.DoesNotContain("Your payment wasn't completed", cut.Markup);
    }

    // booking.reminder.upcoming is platform-scoped even though its audience gate is "is a client of this
    // studio" (spec.md's own reasoning): the CRM client row this page resolves is, by construction, linked
    // to the signed-in actor, and ParticipantReminderSweeper addresses it RecipientRef.ForActor.
    [Fact]
    public void ClientTogglingTheUpcomingClassReminder_SavesItAgainstThePersonPlatformScoped()
    {
        var actorId = Guid.NewGuid();

        var cut = RenderFor(openTypes: true, teacher: false, isClient: true, actorId: actorId);
        TypeSwitch(cut, "Upcoming class").Click();

        cut.WaitForAssertion(() => Assert.Contains(_client.PlatformSetCalls, c =>
            c.ActorId == actorId && c.Type == "booking.reminder.upcoming" && c.Channel == NotificationChannel.Email && !c.IsEnabled));
        Assert.Equal(Guid.Empty, _client.LastSetTenantId);
    }

    // payment.client_checkout_abandoned is client/studio-scoped, like booking.confirmed and
    // telegram.waitlist.promoted above — PaymentReminderSweeper addresses the same CRM client this page
    // already resolved, not the person directly.
    [Fact]
    public void ClientTogglingThePaymentAbandonedReminder_SavesItAgainstTheStudio()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);
        TypeSwitch(cut, "Your payment wasn't completed").Click();

        // The tenant comes from the CLIENT ROW (FakeCrm), not from a claim — same reasoning as
        // TogglingAPreference_WritesItWhereTheSenderWillLookForIt above.
        cut.WaitForAssertion(() => Assert.Contains(_client.SetCalls, c =>
            c.TenantId == FakeCrm.TenantIdValue
            && c.RecipientId == $"client:{ClientId}"
            && c.Type == "payment.client_checkout_abandoned"
            && c.Channel == NotificationChannel.Email
            && c.IsEnabled));
    }

    [Fact]
    // #3874 — RenderFor's default connects Telegram, so this row also writes the secondary channel
    // (asserted separately below); "Last*" now reflects whichever channel is written second, so this test
    // checks the PRIMARY channel's own call rather than assuming it is the final one.
    public void HostTogglingTheBookingHostNotifiedSwitch_SavesItAgainstThePersonPlatformScoped()
    {
        var actorId = Guid.NewGuid();

        var cut = RenderFor(teacher: false, isClient: false, host: true, actorId: actorId);
        ToggleChannel(cut, "Someone booked your class", NotificationChannel.Email, off: false);

        Assert.Contains(_client.PlatformSetCalls, c =>
            c.ActorId == actorId && c.Type == "booking.host_notified" && c.Channel == NotificationChannel.Email && c.IsEnabled);
        Assert.Equal(Guid.Empty, _client.LastSetTenantId);
    }

    // #3874 — a row labelled "Email · Telegram" must mute BOTH channels it names. Before this fix,
    // OnToggleAsync wrote a preference for the primary channel (Email) only; SecondaryChannel drove the
    // composed label and nothing else, so a host with Telegram connected who switched the row off stopped
    // the e-mail and kept receiving the Telegram message. RenderFor's default (telegramConnected: true)
    // means the label is showing "Email · Telegram", so both channels must be persisted.
    [Fact]
    public void HostTogglingTheBookingHostNotifiedSwitch_MutesBothChannelsTheRowNames()
    {
        var actorId = Guid.NewGuid();

        var cut = RenderFor(teacher: false, isClient: false, host: true, actorId: actorId);
        OpenMenu(cut, "Someone booked your class");
        cut.Find(".ns-menu-item[data-all]").Click();

        Assert.Contains(_client.PlatformSetCalls, c =>
            c.ActorId == actorId && c.Type == "booking.host_notified" && c.Channel == NotificationChannel.Email && !c.IsEnabled);
        Assert.Contains(_client.PlatformSetCalls, c =>
            c.ActorId == actorId && c.Type == "booking.host_notified" && c.Channel == NotificationChannel.Telegram && !c.IsEnabled);
    }

    // The other half: when Telegram is NOT connected, the label reads "Email" alone (ChannelLabel only
    // composes the secondary channel once it is reachable), and the row's own gate (IsChannelConnected on
    // the PRIMARY channel) keeps it live regardless. The switch must write only the channel it actually names
    // — writing a Telegram preference nobody's label mentions would be a silent, undiscoverable side effect.
    [Fact]
    public void HostTogglingTheSwitch_WithTelegramDisconnected_WritesOnlyTheChannelTheRowNames()
    {
        var actorId = Guid.NewGuid();

        var cut = RenderFor(teacher: false, isClient: false, host: true, actorId: actorId, telegramConnected: false);
        OpenMenu(cut, "Someone booked your class");
        cut.Find(".ns-menu-item[data-all]").Click();

        var call = Assert.Single(_client.PlatformSetCalls);
        Assert.Equal(NotificationChannel.Email, call.Channel);
    }

    // #3841 — turning a row ON is the opt-in gesture the push-permission wiring hooks: only opt-outable
    // rows reach OnToggleAsync at all (Transactional renders no toggle), so a call here already IS "opted
    // into a push-eligible category," per docs/ui/blueprints/mobile-pwa-experience.md §Push Notification
    // Readiness. Never on load — JSInterop starts empty, and nothing here renders before the toggle fires.
    [Fact]
    public void TurningAPreferenceOn_RequestsBrowserPushPermission()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "flowosRequestPushPermission");

        TypeSwitch(cut, "A seat freed up for you").Click();   // off
        TypeSwitch(cut, "A seat freed up for you").Click();   // back on

        cut.WaitForAssertion(() => Assert.Single(JSInterop.Invocations, i => i.Identifier == "flowosRequestPushPermission"));
    }

    // The mirror case: turning a row OFF declines nothing new to ask for — the browser permission dialog
    // is only ever offered on the transition TO enabled.
    [Fact]
    public void TurningAPreferenceOff_DoesNotRequestPushPermission()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);

        TypeSwitch(cut, "A seat freed up for you").Click();

        cut.WaitForAssertion(() => Assert.False(_client.LastSetIsEnabled));
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "flowosRequestPushPermission");
    }

    // #3874 read side — the platform-preference load used to do `_enabled[pref.NotificationType] =
    // pref.IsEnabled` for every row regardless of channel, so whichever row the loop saw LAST decided the
    // toggle's on-screen state. With two channel rows disagreeing, the row must reflect the PRIMARY
    // channel's value (Email here), not an arbitrary "last loaded" one.
    [Fact]
    public void ReadingTwoChannelRowsForOneType_EachChannelKeepsItsOwnState()
    {
        var actorId = Guid.NewGuid();
        _client.PlatformPreferences =
        [
            new NotificationPreferenceDto(Guid.NewGuid(), $"actor:{actorId}", "booking.host_notified", NotificationChannel.Telegram.ToString(), true),
            new NotificationPreferenceDto(Guid.NewGuid(), $"actor:{actorId}", "booking.host_notified", NotificationChannel.Email.ToString(), false),
        ];

        var cut = RenderFor(teacher: false, isClient: false, host: true, actorId: actorId);

        // #7055 — each channel keeps its own state: Email off, Telegram on, whichever loaded last.
        Assert.Contains(cut.FindAll(".ns-ch-off"), e => e.TextContent.Trim().StartsWith("Email"));
        Assert.Contains(cut.FindAll(".ns-ch-active"), e => e.TextContent.Trim().StartsWith("Telegram"));
    }

    // #2860 — booking.confirmed is Transactional: always-on, no toggle, so a person cannot turn off the
    // receipt of a booking they made. #5603 removed the per-row "always on" badge; #5730 removed the
    // category header's own "· always on" suffix too (owner ruling, chat 2026-09-17) — nothing on this
    // surface states the fact anymore, it is simply true.
    // D52-X27 (#11364): the groups of push types show only to a person who has that relation.
    [Fact]
    public void AStudent_SeesTheGroupIAttend_AndNotTheLeadersOrTheSpaces()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);

        Assert.NotEmpty(cut.FindAll("[data-push-group=Learn]"));
        Assert.NotEmpty(cut.FindAll("[data-push-group=Conversations]"));
        Assert.Empty(cut.FindAll("[data-push-group=Lead]"));
        Assert.Empty(cut.FindAll("[data-push-group=Space]"));
    }

    [Fact]
    public void ALeader_SeesIAttendOnlyWhenAStudent_AndTheLeadersGroup()
    {
        var cut = RenderFor(openTypes: true, teacher: true, isClient: false, scope: NotificationsScope.Account, openChannelMenu: false);

        Assert.NotEmpty(cut.FindAll("[data-push-group=Lead]"));
        Assert.Empty(cut.FindAll("[data-push-group=Learn]"));
        Assert.Empty(cut.FindAll("[data-push-group=Space]"));
    }

    // #11364 review: a student whose only bookings are studio-less (no CRM client) and an instructor linked to an account with no Teacher role are pushed too, so they see their groups.
    [Fact]
    public void AStudentWhoOnlyBooksWithoutAStudio_SeesTheGroupIAttend()
    {
        _client.Relations = new PushRelations(HasBookings: true, LeadsAClass: false, HasPaid: false);

        var cut = RenderFor(openTypes: true, teacher: false, isClient: false, scope: NotificationsScope.Account, openChannelMenu: false);

        Assert.NotEmpty(cut.FindAll("[data-push-group=Learn]"));
        Assert.Empty(cut.FindAll("[data-push-group=Lead]"));
    }

    [Fact]
    public void AnInstructorLinkedToTheAccount_WithNoTeacherRole_SeesTheLeadersGroup()
    {
        _client.Relations = new PushRelations(HasBookings: false, LeadsAClass: true, HasPaid: false);

        var cut = RenderFor(openTypes: true, teacher: false, isClient: false, scope: NotificationsScope.Account, openChannelMenu: false);

        Assert.NotEmpty(cut.FindAll("[data-push-group=Lead]"));
        Assert.Empty(cut.FindAll("[data-push-group=Learn]"));
    }

    // D52-X39e (#11551): «Оплата» also covers gifts, so a person who has paid sees it though they learn nowhere — that row alone, and no other of «Я вчуся».
    [Fact]
    public void APayerWhoLearnsNowhere_SeesThePaymentRowAlone()
    {
        _client.Relations = new PushRelations(HasBookings: false, LeadsAClass: false, HasPaid: true);

        var cut = RenderFor(openTypes: true, teacher: false, isClient: false, scope: NotificationsScope.Account, openChannelMenu: false);

        Assert.NotEmpty(cut.FindAll("[data-push-group=Learn]"));
        Assert.Equal(["learn.payment"], cut.FindAll("[data-push-row]").Select(r => r.GetAttribute("data-push-row")).Where(id => id!.StartsWith("learn.", StringComparison.Ordinal)));
        Assert.Contains("reminders, unfinished payment, gifts", cut.Markup, StringComparison.Ordinal);
    }

    // D52-X63r, board NotifTypesSeek — «Заняття, які ви шукали» follows the «Шукаю» request, not the bookings: it is the only row of «Я вчуся» for someone who only searches,
    // and a learner without a request does not see it.
    [Fact]
    public void ASeeker_SeesTheSeekRowAlone()
    {
        _client.Relations = new PushRelations(HasBookings: false, LeadsAClass: false, HasPaid: false, HasSeek: true);
        var seeker = RenderFor(openTypes: true, teacher: false, isClient: false, scope: NotificationsScope.Account, openChannelMenu: false);
        Assert.Equal(["learn.seekMatch"], seeker.FindAll("[data-push-row]").Select(r => r.GetAttribute("data-push-row")).Where(id => id!.StartsWith("learn.", StringComparison.Ordinal)));
    }

    [Fact]
    public void ALearnerWithoutARequest_DoesNotSeeTheSeekRow()
    {
        _client.Relations = new PushRelations(HasBookings: true, LeadsAClass: false, HasPaid: false);
        var learner = RenderFor(openTypes: true, teacher: false, isClient: false, scope: NotificationsScope.Account, openChannelMenu: false);
        Assert.DoesNotContain("learn.seekMatch", learner.FindAll("[data-push-row]").Select(r => r.GetAttribute("data-push-row")));
    }

    [Fact]
    public void AStudentWhoHasPaidToo_SeesEveryRowOfIAttend()
    {
        _client.Relations = new PushRelations(HasBookings: true, LeadsAClass: false, HasPaid: true);

        var cut = RenderFor(openTypes: true, teacher: false, isClient: false, scope: NotificationsScope.Account, openChannelMenu: false);

        Assert.Equal(
            ["learn.reminder", "learn.changes", "learn.cancellation", "learn.payment"],
            cut.FindAll("[data-push-row]").Select(r => r.GetAttribute("data-push-row")).Where(id => id!.StartsWith("learn.", StringComparison.Ordinal)));
    }

    // #11551, board NotifTypes — every row of the second level is the board's row: no icon disc, whatever list it stands in.
    [Fact]
    public void EveryRowOfTheSecondLevel_IsTheBoardsRow_WithoutAnIconDisc()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);

        var rows = cut.FindAll(".asr");
        Assert.True(rows.Count >= 8, $"only {rows.Count} rows");
        Assert.All(rows, r => Assert.Contains("asr--types", r.ClassList));
        Assert.Empty(cut.FindAll(".asr-av"));
        Assert.All(cut.FindAll(".ns-cat"), c => Assert.Contains("ns-cat-types", c.ClassList));
    }

    // The Teacher body has no board of this kind: it keeps its list.
    [Fact]
    public void TheTeacherBody_KeepsItsRows()
    {
        var cut = RenderFor(teacher: true, isClient: false, scope: NotificationsScope.Teacher, openChannelMenu: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".asr--settings .asr-av")));
        Assert.Empty(cut.FindAll(".asr--types"));
        Assert.Empty(cut.FindAll(".ns-cat-types"));
    }

    [Fact]
    public void ANobody_SeesNeitherRelationGroup_OnlyTheConversations()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: false, scope: NotificationsScope.Account, openChannelMenu: false);

        Assert.Empty(cut.FindAll("[data-push-group=Learn]"));
        Assert.Empty(cut.FindAll("[data-push-group=Lead]"));
        Assert.NotEmpty(cut.FindAll("[data-push-group=Conversations]"));
    }

    [Fact]
    public void AHost_SeesMySpace()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: false, host: true, scope: NotificationsScope.Account, openChannelMenu: false);

        Assert.NotEmpty(cut.FindAll("[data-push-group=Space]"));
        Assert.Empty(cut.FindAll("[data-push-group=Lead]"));
    }

    // D52-X63r — one switch for the «Шукаю» notice: off holds the push, the e-mail and the Telegram of the same key (the e-mail is on by default, so the choice is stored).
    [Fact]
    public void SwitchingTheSeekRowOff_HoldsPushEmailAndTelegramOfTheNotice()
    {
        _client.Relations = new PushRelations(HasBookings: false, LeadsAClass: false, HasPaid: false, HasSeek: true);
        var cut = RenderFor(openTypes: true, teacher: false, isClient: false, scope: NotificationsScope.Account, openChannelMenu: false);

        PushRowSwitch(cut, "Classes you were looking for").Click();

        Assert.Equal(
            [NotificationChannel.WebPush, NotificationChannel.Email, NotificationChannel.Telegram],
            _client.PlatformSetCalls.Where(c => c.Type == "seek.match" && !c.IsEnabled).Select(c => c.Channel));
    }

    // The switch of a row writes the WebPush preference of its key, against the person — also for a cancellation, a receipt whose other channels stay on.
    [Fact]
    public void SwitchingTheCancellationRowOff_SavesTheWebPushPreference_AgainstThePerson()
    {
        var actorId = Guid.NewGuid();
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true, actorId: actorId);

        PushRowSwitch(cut, "Cancellation").Click();

        Assert.Equal(actorId, _client.LastPlatformSetActorId);
        Assert.Equal("booking.participant_cancelled", _client.LastPlatformSetNotificationType);
        Assert.Equal(NotificationChannel.WebPush, _client.LastPlatformSetChannel);
        Assert.False(_client.LastPlatformSetIsEnabled);
        Assert.Equal("false", PushRowSwitch(cut, "Cancellation").GetAttribute("aria-checked"));
    }

    [Fact]
    public void ARowWhosePushIsSwitchedOff_IsShownOff_AndNeverForTheHowWasItRow()
    {
        _client.PlatformPreferences =
        [
            new NotificationPreferenceDto(Guid.NewGuid(), "actor:x", "booking.participant_cancelled", NotificationChannel.WebPush.ToString(), false),
        ];

        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);

        Assert.Equal("false", PushRowSwitch(cut, "Cancellation").GetAttribute("aria-checked"));
        Assert.Equal("true", PushRowSwitch(cut, "Class changes").GetAttribute("aria-checked"));
        var howWasIt = cut.FindAll(".asr").Single(r => r.QuerySelector(".asr-title")?.TextContent == "«How did it go?»");
        Assert.Null(howWasIt.QuerySelector("[role=switch]"));
    }

    // #12375 — «Запити просторів» belongs to «Простір шукає викладача»: with its release flag off nothing can send it, so the row is not offered.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSpaceRequestsRow_FollowsTheSeekTeacherFlag(bool flagOn)
    {
        if (flagOn)
            Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeekTeacher));

        var cut = RenderFor(openTypes: true, teacher: true, isClient: false, scope: NotificationsScope.Account, openChannelMenu: false);

        var rows = cut.FindAll("[data-push-row]").Select(r => r.GetAttribute("data-push-row")).ToList();
        Assert.Contains("lead.reminder", rows);
        Assert.Equal(flagOn, rows.Contains("lead.spaceSeek"));
    }

    private static AngleSharp.Dom.IElement PushRowSwitch(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string title) =>
        cut.FindAll("[data-push-list] .asr").Single(r => r.QuerySelector(".asr-title")?.TextContent == title).QuerySelector("[role=switch]")!;

    [Fact]
    public void BookingConfirmed_IsMandatory_WithNoSwitch()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);

        // #7055 — groups are by topic now; the Transactional row sits under «Bookings» and says it is mandatory.
        Assert.DoesNotContain("Transactional", cut.Markup);
        Assert.Contains("Bookings", cut.Markup);
        var row = cut.FindAll(".asr").Single(r => r.QuerySelector(".asr-title")?.TextContent == "Booking confirmed");
        Assert.Null(row.QuerySelector("[role=switch]"));
        Assert.NotNull(row.QuerySelector(".ns-mandatory"));
        // The Operational rows switch (waitlist plus the two #5724 reminders) — never one for booking.confirmed itself.
        Assert.Equal(3, cut.FindAll(".ns-list:not(.ns-digest):not([data-push-list]) .asr [role=switch]").Count);
    }

    // #2860 — a Telegram-delivered row's toggle is live only when Telegram is connected. Disconnected, the
    // waitlist toggle is disabled and a connect hint appears (the setting is not lost — the channel is).
    [Fact]
    public void AnUnconnectedTelegramChannel_DisablesTheSwitch_AndMarksTheChannelNotConnected()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true, telegramConnected: false);

        // The waitlist row is the only one gated on Telegram (the #5724 reminders are Email-primary); find it by title.
        Assert.True(TypeSwitch(cut, "A seat freed up for you").HasAttribute("disabled"));
        Assert.NotEmpty(cut.FindAll(".ns-ch-unavail"));
    }

    // Email is always reachable (the person's own address), so a teacher's collaboration toggle is never
    // gated — it is live with no connect hint regardless of Telegram.
    [Fact]
    public void AnEmailDeliveredRow_IsNeverGated_EvenWithTelegramDisconnected()
    {
        var cut = RenderFor(teacher: true, isClient: false, telegramConnected: false);

        // #3645 — a Teacher also gets the booking.host_notified row now (Email + Telegram-once-connected);
        // its Telegram half is unreachable here (disconnected), but the row's PRIMARY gate is Email, which
        // is never disconnected — so every checkbox on this surface stays live, none disabled.
        var triggers = cut.FindAll(".ns-more:not([data-channel-menu])");
        Assert.NotEmpty(triggers);
        Assert.All(triggers, t => Assert.False(t.HasAttribute("disabled")));
        Assert.Empty(cut.FindAll(".ns-gate-hint"));
    }

    // #2861 — enabling quiet hours persists it (server-side) and reveals the from/to window; the section is
    // present for every person (it is their own, tenant-agnostic setting).
    [Fact]
    public void EnablingQuietHours_PersistsIt_AndRevealsTheWindow()
    {
        var cut = RenderFor(teacher: false, isClient: true);

        cut.WaitForAssertion(() => Assert.Contains("Quiet hours", cut.Markup));
        Assert.Empty(cut.FindAll(".ftf"));   // off → no window yet

        cut.Find(".ns-quiet-hours button[role=switch]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.LastQuietHoursEnabled);
            Assert.Equal(2, cut.FindAll(".ftf").Count);   // from + to appear
        });

        // #3421 — this row used to be two native <input type="time">, whose 12h/24h form follows the
        // BROWSER's UI locale and so rendered «10:00 PM» in a 24-hour product. Asserting the absence is
        // the regression guard for THIS surface; FlowTimeFieldTests covers the component's own 24h
        // guarantee. Without this line the window could silently revert to a native input and the count
        // above would still be satisfied by something else.
        Assert.Empty(cut.FindAll("input[type=time]"));
    }

    // #2862 — enabling the daily digest persists the cadence.
    [Fact]
    public void TheOnOffSettings_AreSwitchesWithAName_NotCheckboxes()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ns-digest button[role=switch]")));

        // D52-K16a: one setting that is on or off and acts at once is a switch; a checkbox is only for picking several from a list.
        Assert.Empty(cut.FindAll(".ns-quiet-hours input[type=checkbox], .ns-digest input[type=checkbox]"));
        Assert.All(cut.FindAll(".ns-quiet-hours button[role=switch], .ns-digest button[role=switch]"),
            s => Assert.False(string.IsNullOrWhiteSpace(s.GetAttribute("aria-label"))));
    }

    [Fact]
    public void EnablingDailyDigest_PersistsTheCadence()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ns-digest button[role=switch]")));

        cut.Find(".ns-digest button[role=switch]").Click();

        cut.WaitForAssertion(() => Assert.Equal(DigestCadence.Daily, _client.LastSetCadence));
    }

    [Fact]
    public void TelegramDisconnect_LivesInTheChannelMenu_AndAsksToConfirm()
    {
        var cut = RenderFor(teacher: false, isClient: true);

        cut.Find(".ns-menu-item[data-action=telegram-disconnect]").Click();

        Assert.NotNull(cut.Find(".ns-menu-item[data-action=telegram-confirm-disconnect]"));
    }

    [Fact]
    public void TelegramConnectable_ShowsEnterCodeAction()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramConnected: false);

        Assert.NotNull(cut.Find(".ns-menu-item[data-action=telegram-enter-code]"));
        Assert.Empty(cut.FindAll("input.ns-row-code-input"));
    }

    // #7117 — every channel row's Trailing slot carries exactly one control, the «⋯» trigger; connect, disconnect
    // and the code entry all live in the menu it opens (§6a reserves the slot for one).
    [Fact]
    public void TheChannelRow_LeavesExactlyOneControlInTrailing()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramConnected: false);

        var trailing = cut.FindAll(".asr-trailing")
            .Single(t => t.QuerySelector(".ns-more[data-channel-menu]") is not null);

        Assert.Single(trailing.Children);
        Assert.Contains(cut.FindAll("a.ns-menu-item"), a => a.TextContent.Contains("Connect", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TelegramCodeEntry_LivesOutsideTrailing_AfterItIsRevealed()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramConnected: false);

        Assert.Empty(cut.FindAll(".ns-telegram-code"));

        cut.Find(".ns-menu-item[data-action=telegram-enter-code]").Click();

        Assert.Single(cut.FindAll("input.ns-row-code-input"));
        Assert.Empty(cut.FindAll(".asr-trailing input.ns-row-code-input"));
        Assert.Empty(cut.FindAll(".asr-trailing .ns-telegram-code"));
    }

    [Fact]
    public void TelegramEnterCode_RevealsInputAndConfirmButton()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramConnected: false);

        cut.Find(".ns-menu-item[data-action=telegram-enter-code]").Click();

        Assert.Single(cut.FindAll("input.ns-row-code-input"));
        Assert.NotNull(cut.FindAll("button.ns-row-action")
            .FirstOrDefault(b => b.TextContent.Contains("Confirm", StringComparison.OrdinalIgnoreCase)));
    }

    // D45-V3 (#7652): the key is active with no code; pressed, it shows the error under the field and adopts nothing.
    [Fact]
    public void TelegramEnterCode_WithNoCode_TheKeyIsActive_AndShowsTheErrorUnderTheField()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramConnected: false);

        cut.Find(".ns-menu-item[data-action=telegram-enter-code]").Click();
        var key = cut.FindAll("button.ns-row-action")
            .First(b => b.TextContent.Contains("Confirm", StringComparison.OrdinalIgnoreCase));
        Assert.False(key.HasAttribute("disabled"));
        key.Click();

        Assert.NotNull(cut.Find("#telegram-adoption-code-err"));
        Assert.Equal("true", cut.Find("input.ns-row-code-input").GetAttribute("aria-invalid"));
        Assert.Contains(cut.FindAll("a.ns-menu-item"),
            a => a.TextContent.Contains("Connect", StringComparison.OrdinalIgnoreCase));
    }

    // A wrong code must not connect anything, and the row stays connectable so the person can try again.
    [Fact]
    public void TelegramEnterCode_WithAWrongCode_ShowsAMessageAndStaysDisconnected()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramConnected: false);

        cut.Find(".ns-menu-item[data-action=telegram-enter-code]").Click();
        cut.Find("input.ns-row-code-input").Change("WRONGCODE");
        cut.FindAll("button.ns-row-action")
            .First(b => b.TextContent.Contains("Confirm", StringComparison.OrdinalIgnoreCase))
            .Click();

        Assert.NotEmpty(cut.FindAll(".flow-inline-message-error"));
        Assert.Contains(cut.FindAll("a.ns-menu-item"),
            a => a.TextContent.Contains("Connect", StringComparison.OrdinalIgnoreCase));
    }

    // The valid-code path: the row re-renders connected, the same outcome the Connect deep-link produces.
    [Fact]
    public void TelegramEnterCode_WithTheRightCode_ShowsConnected()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramConnected: false);

        cut.Find(".ns-menu-item[data-action=telegram-enter-code]").Click();
        cut.Find("input.ns-row-code-input").Change("VALIDCODE");
        cut.FindAll("button.ns-row-action")
            .First(b => b.TextContent.Contains("Confirm", StringComparison.OrdinalIgnoreCase))
            .Click();

        Assert.Contains("Connected", cut.Markup);
        Assert.Empty(cut.FindAll("input.ns-row-code-input"));
    }

    // #7117 — replaces MultiStudioNote (#5826): a client of several spaces gets a channel row for EACH, not a
    // note that the rest are not shown.
    [Fact]
    public void MultiStudioClient_GetsAChannelRowForEveryStudio()
    {
        var cut = RenderFor(teacher: false, isClient: true, additionalStudioCount: 2, openChannelMenu: false);

        Assert.Equal(3, cut.FindAll(".ns-more[data-channel-menu]").Count);
        Assert.Contains("Connect to notifications about learning-space events", cut.Markup);
        Assert.Empty(cut.FindAll("p.ns-note"));
        Assert.DoesNotContain("other studio", cut.Markup);
    }

    // #5826 — a client of exactly one studio is the common case and must not see a note about studios
    // that do not exist.
    [Fact]
    public void SingleStudioClient_ShowsNoMultiStudioNote()
    {
        var cut = RenderFor(teacher: false, isClient: true);

        Assert.DoesNotContain("other studio", cut.Markup);
    }

    // #5825 — the bug this fixes: a resolved tenant (>=1 studio, or a staff claim) used to skip the
    // platform-binding query entirely, so a person whose platform Telegram IS verified (DEC-101/ADR-0005)
    // saw the plain tenant-scoped copy with no acknowledgment of it — reading as if the platform binding
    // does not exist the moment a studio relationship happens to be resolved.
    [Fact]
    public void ClientWithVerifiedPlatformTelegram_NotConnectedForStudio_SeesPlatformVerifiedCopy()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramConnected: false, platformTelegramConnected: true);

        Assert.Contains(
            "Your Telegram is verified, but you haven't connected it for this studio yet.",
            cut.Markup);
    }

    [Fact]
    public void ClientWithVerifiedPlatformTelegram_StudioHasNoBot_SeesPlatformVerifiedNamedCopy()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramHasNoBot: true, platformTelegramConnected: true);

        Assert.Contains(
            $"Your Telegram is verified, but {FakeCrm.TenantNameValue} has not set up a Telegram bot yet.",
            cut.Markup);
    }

    [Fact]
    public void StaffWithVerifiedPlatformTelegram_NotConnected_SeesStaffFramedPlatformVerifiedCopy()
    {
        var cut = RenderFor(teacher: true, isClient: false, telegramConnected: false, platformTelegramConnected: true);

        Assert.Contains(
            "Your Telegram is verified, but you haven't connected it here yet.",
            cut.Markup);
    }

    [Fact]
    public void StaffWithVerifiedPlatformTelegram_Unavailable_SeesStaffFramedPlatformVerifiedCopy()
    {
        var cut = RenderFor(teacher: true, isClient: false, telegramHasNoBot: true, platformTelegramConnected: true);

        Assert.Contains(
            "Your Telegram is verified, but no Telegram bot is set up yet",
            cut.Markup);
    }

    // The control: already-connected tenant-scoped delivery says nothing extra — the platform fact adds
    // nothing once delivery already works.
    [Fact]
    public void ClientWithVerifiedPlatformTelegram_AlreadyConnectedForStudio_SeesNoPlatformVerifiedCopy()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramConnected: true, platformTelegramConnected: true);

        Assert.DoesNotContain("Your Telegram is verified, but", cut.Markup);
        Assert.Contains("booking and waitlist updates arrive here", cut.Markup);
    }

    // #3868 secondary gap: when a real studio IS resolved (a CRM client) and its bot isn't configured, the
    // row names which studio it is talking about instead of the unnamed "this studio."
    [Fact]
    public void ClientOfAStudioWithNoBot_NamesTheStudioInTheDeliveryRow()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramHasNoBot: true);

        Assert.Contains($"{FakeCrm.TenantNameValue} has not set up a Telegram bot yet.", cut.Markup);
        Assert.DoesNotContain("This studio has not set up a Telegram bot yet.", cut.Markup);
    }

    // #5603 — a practitioner (staff tenant claim, no CRM client relationship of their own) reads about
    // THEIR OWN events, not a studio's client-facing bookings — the copy must say so, not reuse the
    // client-framed sentence.
    [Fact]
    public void APureStaffPerson_SeesStaffFramedTelegramCopy_NotClientFramedCopy()
    {
        var cut = RenderFor(teacher: true, isClient: false);

        Assert.Contains("your own events", cut.Markup);
        Assert.DoesNotContain("booking and waitlist updates arrive here", cut.Markup);
    }

    [Fact]
    public void APureStaffPerson_TelegramConnectable_SeesStaffFramedCopy()
    {
        var cut = RenderFor(teacher: true, isClient: false, telegramConnected: false);

        Assert.Contains("notify you about your own events", cut.Markup);
        Assert.DoesNotContain("the same one used for bookings", cut.Markup);
    }

    // #5730 — #5603 shipped NotConnectedStaff still saying "your studio's Telegram bot" and "the same one
    // clients use for bookings", directly contradicting #5603's own DoD ("copy no longer mentions a studio
    // on a practitioner ... surface"). Assert the words are gone, not just that the client-framed sentence
    // is gone — the prior test passed with both bugs present, because it only checked for the WRONG phrase.
    [Fact]
    public void APureStaffPerson_TelegramConnectable_NeverMentionsStudioOrClients()
    {
        var cut = RenderFor(teacher: true, isClient: false, telegramConnected: false);

        Assert.DoesNotContain("studio", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("client", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    // #5730 — the Unavailable branch (no DeepLink at all) was left unbranched by #5603: a pure-staff
    // person whose own studio has no bot configured saw "This studio has not set up a Telegram bot yet",
    // the third-person "this studio" framing that only makes sense for a client reading about a studio
    // they attend, not a teacher reading about their own workplace's bot. Verified live on staging-style
    // demo data (s6.teacher@demo.flowos.ua, a pure-staff account) before this fix.
    [Fact]
    public void APureStaffPerson_TelegramUnavailable_NeverMentionsStudio()
    {
        var cut = RenderFor(teacher: true, isClient: false, telegramHasNoBot: true);

        Assert.DoesNotContain("studio", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("client", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    // The control: a CRM client still gets the studio-named Unavailable text (unchanged behaviour).
    [Fact]
    public void AClientOfTheStudio_KeepsStudioNamedUnavailableCopy()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramHasNoBot: true);

        Assert.Contains("has not set up a Telegram bot yet", cut.Markup);
    }

    // A CRM client (student) keeps the original client-framed copy — the branch must not regress the
    // far more common audience while fixing the staff one.
    [Fact]
    public void AClientOfTheStudio_KeepsClientFramedTelegramCopy()
    {
        var cut = RenderFor(teacher: false, isClient: true);

        Assert.Contains("booking and waitlist updates arrive here", cut.Markup);
        Assert.DoesNotContain("your own events", cut.Markup);
    }

    // #5810 — the dual-hat person #5603 left unsolved: a teacher who is ALSO a CRM client of the resolved
    // tenant used to fall through _isStaffTenant's studios.Count == 0 exclusion into the client-framed
    // copy, on every surface this body renders on including /practitioner/settings. Verified live on
    // staging against stand.host (a demo host who is also a CRM client of their own demo studio).
    [Fact]
    public void ADualHatTeacherWhoIsAlsoAClient_SeesStaffFramedTelegramCopy()
    {
        var cut = RenderFor(teacher: true, isClient: true);

        Assert.Contains("your own events", cut.Markup);
        Assert.DoesNotContain("booking and waitlist updates arrive here", cut.Markup);
    }

    [Fact]
    public void ADualHatHostWhoIsAlsoAClient_SeesStaffFramedTelegramCopy()
    {
        var cut = RenderFor(teacher: false, host: true, isClient: true);

        Assert.Contains("your own events", cut.Markup);
        Assert.DoesNotContain("booking and waitlist updates arrive here", cut.Markup);
    }

    // #5603 — the first category eyebrow carries the no-top-padding modifier the mockup has always shown;
    // every subsequent eyebrow does not. Since #7149 the first one is «Quiet hours».
    [Fact]
    public void FirstCategoryEyebrow_CarriesTheNoTopPaddingModifier()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);

        var eyebrows = cut.FindAll(".ns-cat");
        Assert.True(eyebrows.Count > 1);
        Assert.Contains("ns-cat-first", eyebrows[0].GetAttribute("class"));
        Assert.All(eyebrows.Skip(1), e => Assert.DoesNotContain("ns-cat-first", e.GetAttribute("class")));
    }

    // ── #7149: notifications settings rework ────────────────────────────────────────────────────────────

    [Fact]
    public void Account_FirstScreenHasNoTypesAndNoDigest_AndThereIsNoScopeHeader()
    {
        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);

        var eyebrows = cut.FindAll(".ns-cat").Select(e => e.TextContent.Trim()).ToList();
        Assert.Contains("Quiet hours", eyebrows);
        Assert.DoesNotContain("Digest", eyebrows);
        Assert.DoesNotContain("Booking confirmed", cut.Markup);
        Assert.DoesNotContain("Your notifications", cut.Markup);
    }

    [Fact]
    public void Account_TheSecondLevel_OpensFromTheMoreRow_StartsWithTheDigest_AndGoesBack()
    {
        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false, openTypes: true);

        var header = cut.FindAll(".ns-cat")[0];
        Assert.Equal("Summary", header.TextContent.Trim());
        Assert.Contains("ns-cat-level", header.ClassName);
        Assert.Contains("Day summary", cut.Find(".ns-digest").TextContent);
        Assert.Contains("email · non-urgent only", cut.Find(".ns-digest").TextContent);
        Assert.Contains("Booking confirmed", cut.Markup);
        Assert.Empty(cut.FindAll(".ns-quiet-hours"));

        cut.Find("[data-testid=notif-types-back]").Click();

        Assert.NotEmpty(cut.FindAll(".ns-quiet-hours"));
        Assert.DoesNotContain("Booking confirmed", cut.Markup);
    }

    [Fact]
    public void QuietHoursHint_IsTheShortUrgentOnlyPhrase()
    {
        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);

        Assert.Contains("Urgent notifications only", cut.Find(".ns-quiet-hours").TextContent);
    }

    [Fact]
    public void SpaceRow_ShowsTheStudioLogo_WhenItHasOne_AndTheIconOtherwise()
    {
        _client.StudioLogos[FakeCrm.TenantIdValue] = "logo-key";
        var cut = RenderFor(teacher: false, isClient: true, additionalStudioCount: 1, openChannelMenu: false);

        var avatars = cut.FindAll(".ns-list .asr-av").Where(a => a.ParentElement!.TextContent.Contains("Studio")).ToList();
        Assert.Equal("/media/logo-key", avatars[0].QuerySelector("img.asr-av-img")!.GetAttribute("src"));
        Assert.Null(avatars[1].QuerySelector("img"));
    }

    [Fact]
    public void SpaceRowIndicator_DrawsTelegram_WhenConnected()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramConnected: true, openChannelMenu: false);

        Assert.Single(cut.Find(".ns-chans-end").QuerySelectorAll(".ns-ch"));
        Assert.Contains("Telegram", cut.Find(".ns-chans-end").TextContent);
    }

    [Fact]
    public void SpaceRowIndicator_DrawsNothing_WhenTelegramIsNotConnected_AndPrintsNoStateSuffix()
    {
        var cut = RenderFor(teacher: false, isClient: true, telegramConnected: false, openChannelMenu: false);

        Assert.Empty(cut.FindAll(".ns-chans-end .ns-ch"));
        Assert.DoesNotContain("not connected", cut.Find(".ns-chans-end").ParentElement!.TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TypeRowIndicator_HasNoStatusText_AndTheSwitchIsDisabledWhenNothingIsConnected()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true, telegramConnected: false, openChannelMenu: false);

        var indicators = cut.FindAll(".asr .ns-ch").Select(c => c.TextContent).ToList();
        Assert.NotEmpty(indicators);
        Assert.All(indicators, t => Assert.DoesNotContain("not connected", t, StringComparison.OrdinalIgnoreCase));
        Assert.All(indicators, t => Assert.DoesNotContain("· off", t, StringComparison.OrdinalIgnoreCase));

        Assert.True(TypeSwitch(cut, "A seat freed up for you").HasAttribute("disabled"));
    }

    [Fact]
    public void TypeRowIndicator_PutsEmailRightmost()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true, openChannelMenu: false);

        var confirmed = cut.FindAll(".asr").First(r => r.TextContent.Contains("Booking confirmed", StringComparison.OrdinalIgnoreCase)
            || r.TextContent.Contains("confirmed", StringComparison.OrdinalIgnoreCase));
        var channels = confirmed.QuerySelectorAll(".ns-ch").Select(c => c.TextContent).ToList();
        Assert.Contains("Email", channels[^1]);
    }

    [Fact]
    public void QuietHours_AreShownAndEditedInTheViewersZone_WhileStayingStoredInTheirOwn()
    {
        JSInterop.Setup<string>("flowosResolvedTimeZone").SetResult("Asia/Tokyo");
        _client.QuietHours = new QuietHoursDto(true, new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC");
        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);

        cut.WaitForAssertion(() =>
        {
            var fields = cut.FindComponents<FlowOS.Web.Components.Shared.FlowTimeField>();
            Assert.Equal("07:00", fields[0].Instance.Value);
            Assert.Equal("16:00", fields[1].Instance.Value);
            Assert.Contains("Asia/Tokyo", cut.Find(".ns-quiet-hours .ns-gate-hint").TextContent);
        });

        var from = cut.FindComponents<FlowOS.Web.Components.Shared.FlowTimeField>()[0];
        cut.InvokeAsync(() => from.Instance.ValueChanged.InvokeAsync("08:00"));

        cut.WaitForAssertion(() => Assert.Equal(new TimeOnly(23, 0), _client.LastQuietHoursStart));
    }

    // #11152 — no zone from the browser (the circuit gone, or a page without the script) is the «nothing resolved» case: the stored zone stays and nothing throws.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void QuietHours_WhenTheBrowserZoneCannotBeRead_KeepTheStoredZone(bool circuitGone)
    {
        Exception failure = circuitGone ? new Microsoft.JSInterop.JSDisconnectedException("circuit already gone") : new Microsoft.JSInterop.JSException("flowosResolvedTimeZone is not defined");
        JSInterop.Setup<string>("flowosResolvedTimeZone").SetException(failure);
        _client.QuietHours = new QuietHoursDto(true, new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC");
        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);

        cut.WaitForAssertion(() =>
        {
            var fields = cut.FindComponents<FlowOS.Web.Components.Shared.FlowTimeField>();
            Assert.Equal("22:00", fields[0].Instance.Value);
            Assert.Equal("07:00", fields[1].Instance.Value);
        });
    }

    [Fact]
    public void TheSwitch_IsDisabled_WhenNoChannelOfTheRowIsConnected()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true, telegramConnected: false, openChannelMenu: false);

        Assert.True(TypeSwitch(cut, "A seat freed up for you").HasAttribute("disabled"));
    }

    private sealed class FakeTelegramDto(FlowOS.Web.Telegram.TelegramConnectionDto dto, bool platformConnected = false)
        : FlowOS.Web.Telegram.ITelegramConnectClient
    {
        public Task<FlowOS.Web.Telegram.TelegramConnectionDto> GetAsync(Guid tenantId, Guid actorId, CancellationToken ct)
            => Task.FromResult(dto);

        public Task<bool> DisconnectAsync(Guid tenantId, Guid actorId, CancellationToken ct) => Task.FromResult(true);

        public Task AdoptAsync(Guid tenantId, Guid actorId, string code, CancellationToken ct) => Task.CompletedTask;

        public Task<bool> HasActivePlatformBindingAsync(Guid actorId, CancellationToken ct) => Task.FromResult(platformConnected);
    }

    // ── #7121 / DEC-167: the person's own Messenger block ───────────────────────────────────────────────

    private static PlatformMessengerSurfaceState Surf(
        MessengerSurface surface, PlatformMessengerConnectionState state, string? name = null, bool available = true, string? link = null) =>
        new(surface, state, name, available, link);

    private FakePlatformMessenger UsePlatformMessenger(params PlatformMessengerSurfaceState[] surfaces)
    {
        var fake = new FakePlatformMessenger(surfaces);
        Services.RemoveAll<FlowOS.Web.Messenger.IPlatformMessengerConnectClient>();
        Services.AddSingleton<FlowOS.Web.Messenger.IPlatformMessengerConnectClient>(fake);
        return fake;
    }

    private static PlatformMessengerSurfaceState[] Both(
        PlatformMessengerConnectionState facebook, PlatformMessengerConnectionState instagram) =>
    [
        Surf(MessengerSurface.Facebook, facebook),
        Surf(MessengerSurface.Instagram, instagram),
    ];

    // Hidden until the operator has configured the platform Page: «помилка» for everyone would be a lie about them.
    [Fact]
    public void PlatformMessenger_NotConfigured_HidesTheWholeBlock()
    {
        UsePlatformMessenger(
            Surf(MessengerSurface.Facebook, PlatformMessengerConnectionState.NotConnected, available: false),
            Surf(MessengerSurface.Instagram, PlatformMessengerConnectionState.NotConnected, available: false));

        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);

        Assert.Empty(cut.FindAll("[data-messenger-state]"));
        Assert.DoesNotContain("Messengers", cut.Markup);
    }

    // Facebook and Instagram are configured separately, so a block can show exactly one row.
    [Fact]
    public void PlatformMessenger_OnlyOneSurfaceConfigured_ShowsOnlyThatRow()
    {
        UsePlatformMessenger(
            Surf(MessengerSurface.Facebook, PlatformMessengerConnectionState.NotConnected),
            Surf(MessengerSurface.Instagram, PlatformMessengerConnectionState.NotConnected, available: false));

        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);

        Assert.Single(cut.FindAll("[data-messenger-state]"));
        Assert.Contains("Messengers", cut.Markup);
    }

    // Person-wide, like Quiet hours: the Teacher and Space scopes do not carry it.
    [Theory]
    [InlineData(NotificationsScope.Teacher)]
    [InlineData(NotificationsScope.Space)]
    public void PlatformMessenger_OutsideTheAccountScope_IsNotShown(NotificationsScope scope)
    {
        UsePlatformMessenger(Both(PlatformMessengerConnectionState.Connected, PlatformMessengerConnectionState.Connected));

        var cut = RenderFor(teacher: true, host: true, isClient: false, scope: scope, openChannelMenu: false);

        Assert.Empty(cut.FindAll("[data-messenger-state]"));
    }

    // The five states, each a dot class PLUS words — never colour alone.
    [Theory]
    [InlineData(PlatformMessengerConnectionState.NotConnected, "not connected", "ns-ch-off")]
    [InlineData(PlatformMessengerConnectionState.AwaitingMessage, "waiting for your message", "ns-ch-half")]
    [InlineData(PlatformMessengerConnectionState.Connected, "connected", "ns-ch-active")]
    [InlineData(PlatformMessengerConnectionState.Revoked, "disconnected", "ns-ch-off")]
    [InlineData(PlatformMessengerConnectionState.Failed, "error", "ns-ch-warn")]
    public void PlatformMessenger_EachState_ShowsItsWordsAndItsDotClass(
        PlatformMessengerConnectionState state, string words, string dotClass)
    {
        UsePlatformMessenger(
            Surf(MessengerSurface.Facebook, state),
            Surf(MessengerSurface.Instagram, PlatformMessengerConnectionState.NotConnected, available: false));

        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);

        var badge = cut.Find("[data-messenger-state]");
        Assert.Contains(words, badge.TextContent);
        Assert.Contains(dotClass, badge.GetAttribute("class"));
    }

    [Fact]
    public void PlatformMessenger_Connected_ShowsTheDisplayName()
    {
        UsePlatformMessenger(Surf(MessengerSurface.Facebook, PlatformMessengerConnectionState.Connected, name: "Ada Lovelace"));

        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);

        Assert.Contains("Ada Lovelace", cut.Find("[data-messenger-state]").TextContent);
    }

    // Reading the page mints nothing: a mint revokes the previous pending code.
    [Fact]
    public void PlatformMessenger_Rendering_NeverMintsACode()
    {
        var fake = UsePlatformMessenger(Both(PlatformMessengerConnectionState.NotConnected, PlatformMessengerConnectionState.NotConnected));

        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);
        cut.Find("[data-channel-menu='messenger-Facebook']").Click();

        Assert.Empty(fake.Connects);
    }

    // «Підключити» mints on THAT tap, for THAT surface, and the strip then offers the link as a plain anchor.
    [Fact]
    public void PlatformMessenger_Connect_MintsForThatSurface_AndThenOffersTheDeepLink()
    {
        var fake = UsePlatformMessenger(Both(PlatformMessengerConnectionState.NotConnected, PlatformMessengerConnectionState.NotConnected));
        fake.OnConnect = surface => fake.Set(Surf(surface, PlatformMessengerConnectionState.AwaitingMessage, link: "https://ig.me/m/flowos.in.ua?ref=abc"));
        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);

        cut.Find("[data-channel-menu='messenger-Instagram']").Click();
        cut.Find("[data-action='messenger-connect']").Click();

        Assert.Equal([MessengerSurface.Instagram], fake.Connects);
        cut.WaitForAssertion(() =>
        {
            var link = cut.Find("[data-action='messenger-open']");
            Assert.Equal("https://ig.me/m/flowos.in.ua?ref=abc", link.GetAttribute("href"));
            Assert.Equal("_blank", link.GetAttribute("target"));
        });
        Assert.Equal(PlatformMessengerConnectionState.NotConnected, fake.Current(MessengerSurface.Facebook).State);
    }

    // A refusal from the domain (the platform Page was un-configured between render and tap) is a message on the
    // page, never an unhandled exception that kills the circuit.
    [Fact]
    public void PlatformMessenger_ARefusedConnect_ShowsAMessage_AndLeavesTheStateAlone()
    {
        var fake = UsePlatformMessenger(Surf(MessengerSurface.Facebook, PlatformMessengerConnectionState.NotConnected));
        fake.OnConnect = _ => throw new InvalidOperationException("messenger.platform_page.not_configured");
        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);
        cut.Find("[data-channel-menu='messenger-Facebook']").Click();

        cut.Find("[data-action='messenger-connect']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".flow-inline-message-error")));
        Assert.Contains("not connected", cut.Find("[data-messenger-state]").TextContent);
        Assert.Empty(cut.FindAll("[data-action='messenger-open']"));
    }

    // The block is an addition to a page that is otherwise fine: if reading it throws, the page still renders.
    [Fact]
    public void PlatformMessenger_AFailingRead_DoesNotTakeThePageDown()
    {
        var fake = UsePlatformMessenger(Both(PlatformMessengerConnectionState.NotConnected, PlatformMessengerConnectionState.NotConnected));
        fake.ThrowOnRead = true;

        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);

        Assert.Empty(cut.FindAll("[data-messenger-state]"));
        Assert.NotEmpty(cut.FindAll(".ns-more[data-channel-menu]"));   // the rest of the page is still there
    }

    // The row does not poll: «Оновити» looks again, and only then does the badge move.
    [Fact]
    public void PlatformMessenger_Refresh_ReadsTheStateAgain()
    {
        var fake = UsePlatformMessenger(
            Surf(MessengerSurface.Facebook, PlatformMessengerConnectionState.AwaitingMessage, link: "https://m.me/fb?ref=abc"),
            Surf(MessengerSurface.Instagram, PlatformMessengerConnectionState.NotConnected, available: false));
        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);
        var readsBefore = fake.Reads;
        fake.Set(Surf(MessengerSurface.Facebook, PlatformMessengerConnectionState.Connected, name: "Ada"));

        Assert.Contains("waiting", cut.Find("[data-messenger-state]").TextContent);
        cut.Find("[data-channel-menu='messenger-Facebook']").Click();
        cut.Find("[data-action='messenger-refresh']").Click();

        cut.WaitForAssertion(() => Assert.Contains("Ada", cut.Find("[data-messenger-state]").TextContent));
        Assert.Equal(readsBefore + 1, fake.Reads);
    }

    // #7216 — the row does not poll, so the waiting note must say that the page will not change by itself and name
    // the action that shows the connection. It used to promise «the connection completes then», which the open page
    // never showed, and a person connected again and again believing it had failed.
    [Fact]
    public void PlatformMessenger_AwaitingNote_NamesTheRefreshAction()
    {
        UsePlatformMessenger(
            Surf(MessengerSurface.Facebook, PlatformMessengerConnectionState.AwaitingMessage, link: "https://m.me/fb?ref=abc"),
            Surf(MessengerSurface.Instagram, PlatformMessengerConnectionState.NotConnected, available: false));
        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);
        cut.Find("[data-channel-menu='messenger-Facebook']").Click();

        var note = cut.Find(".ns-menu-note").TextContent;
        var refresh = cut.Find("[data-action='messenger-refresh']").TextContent.Trim();

        Assert.Contains($"“{refresh}”", note);
        Assert.Contains("does not update by itself", note);
    }

    [Fact]
    public void PlatformMessenger_Disconnect_AsksToConfirmFirst()
    {
        var fake = UsePlatformMessenger(Surf(MessengerSurface.Facebook, PlatformMessengerConnectionState.Connected, name: "Ada"));
        fake.OnDisconnect = surface => fake.Set(Surf(surface, PlatformMessengerConnectionState.Revoked));
        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);
        cut.Find("[data-channel-menu='messenger-Facebook']").Click();

        cut.Find("[data-action='messenger-disconnect']").Click();
        Assert.Empty(fake.Disconnects);
        cut.Find("[data-action='messenger-confirm-disconnect']").Click();

        Assert.Equal([MessengerSurface.Facebook], fake.Disconnects);
        cut.WaitForAssertion(() => Assert.Contains("disconnected", cut.Find("[data-messenger-state]").TextContent));
    }

    [Theory]
    [InlineData(PlatformMessengerConnectionState.Revoked, "Connect again")]
    [InlineData(PlatformMessengerConnectionState.Failed, "Connect again")]
    [InlineData(PlatformMessengerConnectionState.NotConnected, "Connect")]
    public void PlatformMessenger_AwayFromConnected_OffersToConnect(PlatformMessengerConnectionState state, string label)
    {
        UsePlatformMessenger(Surf(MessengerSurface.Facebook, state));
        var cut = RenderFor(teacher: false, isClient: true, openChannelMenu: false);

        cut.Find("[data-channel-menu='messenger-Facebook']").Click();

        Assert.Equal(label, cut.Find("[data-action='messenger-connect']").TextContent.Trim());
    }

    // Facebook/Instagram left the per-space rows: a space row speaks only for what the SPACE can reach.
    [Fact]
    public void SpaceChannelRows_NoLongerMentionFacebookOrInstagram()
    {
        UsePlatformMessenger(Both(PlatformMessengerConnectionState.NotConnected, PlatformMessengerConnectionState.NotConnected));

        var cut = RenderFor(teacher: false, isClient: true, additionalStudioCount: 1, openChannelMenu: false);

        // Re-find before every click: opening a menu re-renders the body and the earlier elements go stale.
        var spaceMenus = cut.FindAll(".ns-more[data-channel-menu]")
            .Select(b => b.GetAttribute("data-channel-menu")!)
            .Where(k => !k.StartsWith("messenger-"))
            .ToList();
        Assert.Equal(2, spaceMenus.Count);
        foreach (var key in spaceMenus)
        {
            cut.Find($".ns-more[data-channel-menu='{key}']").Click();
            Assert.DoesNotContain("Facebook", cut.Find(".ns-menu").TextContent);
            Assert.DoesNotContain("Instagram", cut.Find(".ns-menu").TextContent);
        }

        Assert.Empty(cut.FindAll("[data-action^='messenger-'][data-action$='disconnect']"));
        Assert.DoesNotContain("Facebook/Instagram", cut.Markup);
    }

    private sealed class FakePlatformMessenger(IReadOnlyList<PlatformMessengerSurfaceState> initial)
        : FlowOS.Web.Messenger.IPlatformMessengerConnectClient
    {
        private List<PlatformMessengerSurfaceState> _surfaces = [.. initial];

        public int Reads { get; private set; }
        public bool ThrowOnRead { get; set; }
        public List<MessengerSurface> Connects { get; } = [];
        public List<MessengerSurface> Disconnects { get; } = [];
        public Action<MessengerSurface>? OnConnect { get; set; }
        public Action<MessengerSurface>? OnDisconnect { get; set; }

        public PlatformMessengerSurfaceState Current(MessengerSurface surface) => _surfaces.Single(s => s.Surface == surface);

        public void Set(PlatformMessengerSurfaceState next) =>
            _surfaces = [.. _surfaces.Select(s => s.Surface == next.Surface ? next : s)];

        public Task<IReadOnlyList<PlatformMessengerSurfaceState>> GetAsync(Guid actorId, CancellationToken cancellationToken)
        {
            Reads++;
            if (ThrowOnRead) throw new InvalidOperationException("boom");
            return Task.FromResult<IReadOnlyList<PlatformMessengerSurfaceState>>(_surfaces);
        }

        public Task<string> ConnectAsync(Guid actorId, MessengerSurface surface, CancellationToken cancellationToken)
        {
            Connects.Add(surface);
            OnConnect?.Invoke(surface);
            return Task.FromResult($"https://example.test/{surface}");
        }

        public Task DisconnectAsync(Guid actorId, MessengerSurface surface, CancellationToken cancellationToken)
        {
            Disconnects.Add(surface);
            OnDisconnect?.Invoke(surface);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void NsRowAction_IsDeclaredWithNoFillOrBorder()
    {
        var css = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "Settings", "NotificationsSettingsBody.razor.css"));

        var ruleStart = css.IndexOf(".ns-row-action {", StringComparison.Ordinal);
        Assert.True(ruleStart >= 0, ".ns-row-action must have its own rule — it must not fall through to the unstyled UA <button> default.");

        var ruleBody = css[ruleStart..css.IndexOf('}', ruleStart)];
        Assert.Contains("background: none", ruleBody);
        Assert.Contains("border: none", ruleBody);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }

    private static readonly Guid ClientId = Guid.NewGuid();

    // #7055 — the per-type menu is an inline strip under its row: open it by the row's title, then click the
    // channel item (or «Turn off all»). One menu is open at a time, so `.ns-menu-item` is unambiguous after.
    private static void OpenMenu(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string title) =>
        cut.FindAll(".asr").Single(r => r.QuerySelector(".asr-title")?.TextContent == title)
            .QuerySelector(".ns-more")!.Click();

    private static void ToggleChannel(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string title, NotificationChannel channel, bool off)
    {
        OpenMenu(cut, title);
        var item = cut.Find($".ns-menu-item[data-channel={channel}]");
        Assert.Equal(off ? "true" : "false", item.GetAttribute("aria-checked"));
        item.Click();
    }

    // #7460 layer 2 (board NotifTypes): on the Account second level a type has ONE switch (or «обовʼязкове»), not the «⋯» menu.
    private static AngleSharp.Dom.IElement TypeSwitch(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string title) =>
        cut.FindAll(".asr").Single(r => r.QuerySelector(".asr-title")?.TextContent == title).QuerySelector("[role=switch]")!;

    // #7117 — a person with no studio relationship and no role holds nothing to connect or configure: the
    // channel block is simply absent and the honest note stays (the old per-row "no studio" texts are gone with
    // the delivery rows they described).
    [Fact]
    public void PersonWithNoStudioAndNoRole_SeesNoChannelBlock_OnlyTheNothingToConfigureNote()
    {
        var cut = RenderFor(teacher: false, isClient: false, includeTenantClaim: false);

        Assert.Empty(cut.FindAll(".ns-more[data-channel-menu]"));
        Assert.Single(cut.FindAll("p.ns-note"));
    }

    [Fact]
    public void TheMenuItem_WritesExactlyOneChannel_AndLeavesTheOtherAsItWas()
    {
        var actorId = Guid.NewGuid();
        var cut = RenderFor(teacher: false, isClient: false, host: true, actorId: actorId);

        ToggleChannel(cut, "Someone booked your class", NotificationChannel.Telegram, off: true);

        var call = Assert.Single(_client.PlatformSetCalls);
        Assert.Equal(NotificationChannel.Telegram, call.Channel);
        Assert.False(call.IsEnabled);
        Assert.Contains(cut.FindAll(".ns-ch-off"), e => e.TextContent.Trim().StartsWith("Email"));   // DEC-336: e-mail starts off, and is left as it was
        Assert.Contains(cut.FindAll(".ns-ch-off"), e => e.TextContent.Trim().StartsWith("Telegram"));
    }

    [Fact]
    public void ThereIsNoPageLevelSave_EachSwitchCommitsItself()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);

        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Trim() is "Save" or "Зберегти");
        TypeSwitch(cut, "A seat freed up for you").Click();
        cut.WaitForAssertion(() => Assert.False(_client.LastSetIsEnabled));
    }

    [Fact]
    public void RowsAreGroupedByTopic_NotByTaxonomyCategory()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true);

        var headings = cut.FindAll(".ns-cat").Select(e => e.TextContent.Trim()).ToList();
        Assert.Contains("Bookings", headings);
        Assert.Contains("Payments", headings);
        Assert.DoesNotContain("Operational", headings);
        Assert.DoesNotContain("Transactional", headings);
    }

    [Fact]
    public void AReaderHoldingOneFacet_SeesNoFacetFilter()
    {
        var cut = RenderFor(teacher: false, isClient: true);

        Assert.Empty(cut.FindAll(".seg"));
    }

    // #7117 — the facet filter is gone: what is listed is a consequence of the roles held, and of the category
    // the body lives under.
    [Fact]
    public void TheAccountScope_ListsTheLearnersNotifications_WithNoFilterControl()
    {
        var cut = RenderFor(openTypes: true, teacher: false, isClient: true, host: true, scope: NotificationsScope.Account, openChannelMenu: false);

        Assert.Empty(cut.FindAll(".seg-item"));
        Assert.Contains("A seat freed up for you", cut.Markup);
        Assert.DoesNotContain("Someone booked your class", cut.Markup);
    }

    [Fact]
    public void TheSpaceScope_ListsTheHostsNotifications_WithNoFilterControl()
    {
        var cut = RenderFor(teacher: false, isClient: true, host: true, scope: NotificationsScope.Space, openChannelMenu: false);

        Assert.Empty(cut.FindAll(".seg-item"));
        Assert.Contains("Someone booked your class", cut.Markup);
        Assert.DoesNotContain("A seat freed up for you", cut.Markup);
    }

    // #10677 layer 2 (boards NotifSettingsPushOn / NotifSettingsPushDenied, PushHowTo) — «Push на цьому пристрої» says what THIS device says, and replaces the plain iOS hint of #7455.
    [Theory]
    [InlineData("granted", "on ✓")]
    [InlineData("default", "off")]
    [InlineData("denied", "off in the phone’s settings")]
    [InlineData("ios-tab", "on iPhone")]
    public void ThePushRow_SaysWhatTheDeviceSays(string state, string hint)
    {
        JSInterop.Setup<string>("flowosPushState").SetResult(state);

        var cut = RenderFor(teacher: false, isClient: true);

        cut.WaitForAssertion(() => Assert.Equal(state, cut.Find("[data-testid=push-device-row]").GetAttribute("data-push-state")));
        Assert.Contains(hint, cut.Find("[data-testid=push-device-row]").TextContent);
    }

    [Fact]
    public void ThePushRow_IsNotDrawn_WhenTheBrowserCannotDoPush()
    {
        JSInterop.Setup<string>("flowosPushState").SetResult("unsupported");

        var cut = RenderFor(teacher: false, isClient: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ns-list")));
        Assert.Empty(cut.FindAll("[data-testid=push-device-row]"));
    }

    [Fact]
    public void WhenNotDecided_TheKey_IsTheGestureThatAsksForThePermission()
    {
        JSInterop.Setup<string>("flowosPushState").SetResult("default");
        JSInterop.Setup<string>("flowosRequestPushPermission").SetResult("granted");

        var cut = RenderFor(teacher: false, isClient: true);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=push-device-enable]")));

        cut.Find("[data-testid=push-device-enable]").Click();

        JSInterop.VerifyInvoke("flowosRequestPushPermission", calledTimes: 1);
    }

    [Theory]
    [InlineData("denied")]
    [InlineData("ios-tab")]
    public void WhenThePhoneHasItOffOrItIsASafariTab_HowOpensTheSheet_AndNothingAsksForThePermission(string state)
    {
        JSInterop.Setup<string>("flowosPushState").SetResult(state);

        var cut = RenderFor(teacher: false, isClient: true);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=push-device-how]")));
        Assert.Empty(cut.FindAll(".ph-sheet, .ph-title"));

        cut.Find("[data-testid=push-device-how]").Click();

        cut.WaitForAssertion(() => Assert.Contains("How to turn on notifications", cut.Markup));
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "flowosRequestPushPermission");
    }

    [Fact]
    public void WhenGranted_NothingIsAsked_AndNoKeyIsDrawn()
    {
        JSInterop.Setup<string>("flowosPushState").SetResult("granted");

        var cut = RenderFor(teacher: false, isClient: true);

        cut.WaitForAssertion(() => Assert.Equal("granted", cut.Find("[data-testid=push-device-row]").GetAttribute("data-push-state")));
        Assert.Empty(cut.FindAll("[data-testid=push-device-enable], [data-testid=push-device-how]"));
    }

    // #9400 (board NotifSettingsTeam, DEC-397 item 6) — how the team chats of the person's spaces notify them: «без звуку · лише згадки · усі», one choice for the person, drawn only for a person who is in a team chat.
    private FakeTeamChatSettingsClient TeamSettings()
    {
        var fake = new FakeTeamChatSettingsClient();
        Services.RemoveAll<FlowOS.Web.Conversations.ITeamChatSettingsClient>();
        Services.AddSingleton<FlowOS.Web.Conversations.ITeamChatSettingsClient>(fake);
        return fake;
    }

    [Fact]
    public void APersonInNoTeamChat_IsNotShownTheTeamChatRow_AndNothingSaysOneExists()
    {
        TeamSettings();

        var cut = RenderFor(teacher: false, isClient: true, scope: NotificationsScope.Account);

        Assert.Empty(cut.FindAll("[data-testid=team-chat-setting]"));
        Assert.DoesNotContain("team chat", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AMemberOfATeamChat_SeesTheThreeChoices_WithMentionsOnlyAsTheDefault()
    {
        var team = TeamSettings();
        team.Level = FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.MentionsOnly;

        var cut = RenderFor(teacher: true, scope: NotificationsScope.Account);

        var row = cut.Find("[data-testid=team-chat-setting]");
        Assert.Equal(["muted", "mentions only", "all"], row.QuerySelectorAll(".seg-item").Select(b => b.TextContent.Trim()));
        Assert.Equal("mentions only", row.QuerySelector(".seg-on")!.TextContent.Trim());
    }

    [Theory]
    [InlineData(0, FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.Muted)]
    [InlineData(2, FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.All)]
    public void ChoosingASegment_SavesThatLevel_AtOnce(int index, FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel expected)
    {
        var team = TeamSettings();
        team.Level = FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.MentionsOnly;
        var cut = RenderFor(teacher: true, scope: NotificationsScope.Account);

        cut.FindAll("[data-testid=team-chat-setting] .seg-item")[index].Click();

        cut.WaitForAssertion(() => Assert.Equal([expected], team.Saved));
        Assert.Equal(index, cut.FindAll("[data-testid=team-chat-setting] .seg-item").ToList().FindIndex(b => b.ClassList.Contains("seg-on")));
    }

    [Fact]
    public void ARefusedSave_PutsThePreviousChoiceBack_AndSaysSo()
    {
        var team = TeamSettings();
        team.Level = FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.MentionsOnly;
        team.SetResult = FlowOS.Web.Conversations.ConversationsResult<bool>.NotFound();
        var cut = RenderFor(teacher: true, scope: NotificationsScope.Account);

        cut.FindAll("[data-testid=team-chat-setting] .seg-item")[2].Click();

        cut.WaitForAssertion(() => Assert.Contains("Could not save", cut.Find("[data-testid=team-chat-setting]").TextContent));
        Assert.Equal("mentions only", cut.Find("[data-testid=team-chat-setting] .seg-on").TextContent.Trim());
    }

    // #7371, DEC-273 (boards NotifSettingsMore / NotifCountdown) — the person's own countdown threshold.
    [Fact]
    public void TheCountdownRow_ShowsThePersonsThreshold_AndAPickSavesIt()
    {
        var countdown = new RecordingCountdownClient(CountdownThreshold.Minutes30);
        Services.AddSingleton<ICountdownClient>(countdown);
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.FeedSoonBanner));
        var cut = RenderFor(teacher: false, isClient: true);

        var row = cut.Find("[data-testid=notif-countdown]");
        Assert.Contains("30 min", row.TextContent);
        row.QuerySelector(".op-sheet-trigger")!.Click();

        Assert.Empty(cut.FindAll(".op-sheet-search"));
        cut.FindAll(".op-sheet-opt button").First(b => b.TextContent.Contains("Do not show")).Click();

        Assert.Equal(CountdownThreshold.Off, countdown.Saved);
        Assert.Contains("Do not show", cut.Find("[data-testid=notif-countdown]").TextContent);
    }

    [Fact]
    public void WithoutTheStrip_ThereIsNoCountdownRow() =>
        Assert.Empty(RenderFor(teacher: false, isClient: true).FindAll("[data-testid=notif-countdown]"));

    private sealed class RecordingCountdownClient(CountdownThreshold current) : ICountdownClient
    {
        public CountdownThreshold? Saved { get; private set; }

        public Task<CountdownThreshold> GetAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(current);

        public Task SetAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CountdownThreshold threshold, CancellationToken cancellationToken)
        {
            Saved = threshold;
            return Task.CompletedTask;
        }
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFor(
        bool teacher, bool isClient = false, Guid? actorId = null, Guid? tenantId = null,
        bool telegramConnected = true, bool host = false, bool includeTenantClaim = true,
        bool telegramHasNoBot = false, bool platformTelegramConnected = false, int additionalStudioCount = 0,
        NotificationsScope? scope = null, bool openChannelMenu = true, bool openTypes = false)
    {
        Services.AddSingleton<FlowOS.Web.CRM.ICrmAdminClient>(new FakeCrm(isClient ? ClientId : null, additionalStudioCount));
        // #2860 — a Telegram-delivered row's toggle is live only when Telegram is connected. The base context
        // reports it disconnected; connect it here so the Telegram rows are live (the default), and flip it to
        // exercise the gated state. #3868 — telegramHasNoBot exercises the third ("unavailable", no DeepLink)
        // state, distinct from "connectable" (DeepLink present). #5319 — platformTelegramConnected exercises
        // the no-studio-but-platform-verified sub-state, which only ever matters when there is no tenant.
        Services.RemoveAll<FlowOS.Web.Telegram.ITelegramConnectClient>();
        Services.AddSingleton<FlowOS.Web.Telegram.ITelegramConnectClient>(telegramHasNoBot || platformTelegramConnected
            ? new FakeTelegramDto(
                telegramHasNoBot
                    ? new FlowOS.Web.Telegram.TelegramConnectionDto(false, null)
                    // #5825 — lets a test exercise "connectable, platform verified" for a resolved tenant,
                    // not only "unavailable, platform verified" (the only shape the prior fixture allowed).
                    : new FlowOS.Web.Telegram.TelegramConnectionDto(telegramConnected, telegramConnected ? null : "https://t.me/flowos_bot?start=x"),
                platformTelegramConnected)
            : new FakeTelegram(telegramConnected));

        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "someone@flowos.ua"),
            // #2677 — the address the Email row states, and the one EmailNotificationDispatchWorker resolves an
            // `actor:` ref to. If the fixture had no email, the row could render blank and this suite would not know.
            new(ClaimTypes.Email, "someone@flowos.ua"),
            new("platform_actor_id", (actorId ?? Guid.NewGuid()).ToString()),
        };
        // #3868 — a real student holds NO tenant claim at all (#2659); every prior fixture here stamped one
        // regardless, which never exercised the actual reported shape (zero tenant claim AND zero CRM studios).
        if (includeTenantClaim)
            claims.Add(new Claim("tenant_id", (tenantId ?? Guid.NewGuid()).ToString()));
        if (teacher) claims.Add(new Claim(ClaimTypes.Role, FlowOSRoles.Teacher));
        if (host) claims.Add(new Claim(ClaimTypes.Role, FlowOSRoles.Host));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        // #7117 — what is listed is a consequence of the role the category lives under; absent an explicit scope
        // the fixture picks the one the person's roles lead to (a client → Account, else Teacher, else Space).
        var resolvedScope = scope ?? (isClient ? NotificationsScope.Account
            : teacher ? NotificationsScope.Teacher
            : host ? NotificationsScope.Space
            : NotificationsScope.Account);

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<NotificationsSettingsBody>(c => c.Add(b => b.Scope, resolvedScope)));

        // The channel block's honest-state copy and its actions live in the «⋯» menu; open the first by default.
        if (openChannelMenu && cut.FindAll(".ns-more[data-channel-menu]").Count > 0)
            cut.Find(".ns-more[data-channel-menu]").Click();

        // #7460 layer 2 — the per-type rows are one level below the Account first screen (board NotifTypes).
        if (openTypes)
            cut.Find("[data-testid=notif-types-open] button, [data-testid=notif-types-open] a").Click();

        return cut;
    }

    // #2895 — the tenant-level defaults body (studio-scoped): a tenant claim is all it reads. Staff carry it;
    // without one the body renders nothing (a student would have no studio to configure).
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderTenantDefaults(Guid? tenantId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "owner@flowos.ua"),
            new("tenant_id", (tenantId ?? Guid.NewGuid()).ToString()),
        };
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<TenantNotificationDefaultsBody>());
    }

    // #13448 — the list of kinds carries the class its wrapping rule hangs on; a CSS rule is invisible to a render test.
    [Fact]
    public void SpaceKindsList_IsMarkedSoItsTitlesWrap()
    {
        var cut = RenderFor(teacher: false, isClient: true, host: true, scope: NotificationsScope.Space, openChannelMenu: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ns-list.ns-kinds .asr-title")));
    }

    // #2895 — the body offers the category switch AND the two per-channel switches (Email, Telegram): three
    // inline-save toggles in all.
    [Fact]
    public void TenantDefaultsBody_OffersTheCategoryAndBothChannelToggles()
    {
        var cut = RenderTenantDefaults();

        // The on/off lists (not the quiet-hours list): Operational + Email + Telegram.
        Assert.Equal(3, cut.FindAll(".tnd-list:not(.tnd-quiet-hours) button[role=switch]").Count);   // D52-K16a: single on/off settings are switches
    }

    // #12903 (board NotifSpaceDefaults) — every row is the NotifTypes row: no icon disc, and the Types variant lets a title that
    // does not fit one line wrap, where the Settings variant clips it with an ellipsis («Email увімкнено за замовчуванням»).
    [Fact]
    public void TenantDefaultsBody_RowsAreTypesRows_SoALongTitleWrapsInsteadOfBeingClipped()
    {
        var cut = RenderTenantDefaults();

        var rows = cut.FindAll(".tnd-list .asr");
        Assert.Equal(4, rows.Count);                                  // Operational, Email, Telegram, quiet hours
        Assert.All(rows, r => Assert.Contains("asr--types", r.ClassName));
        Assert.Empty(cut.FindAll(".tnd-list .asr-av"));               // no icon disc
    }

    // #2896 — the quiet-hours row: off by default (window hidden); enabling it saves through the dedicated
    // quiet-hours path.
    [Fact]
    public void TenantDefaultsBody_QuietHoursToggle_HidesWindowWhenOff_AndSavesOnEnable()
    {
        _client.TenantDefaults = TenantNotificationDefaultsDto.Default;   // quiet hours off
        var tenantId = Guid.NewGuid();
        var cut = RenderTenantDefaults(tenantId);

        var qhToggle = cut.FindAll(".tnd-quiet-hours button[role=switch]");
        Assert.Single(qhToggle);
        Assert.Empty(cut.FindAll(".tnd-qh-window"));                      // window hidden while off

        qhToggle[0].Click();

        Assert.Equal(tenantId, _client.LastSetTenantDefaultsTenantId);
        Assert.True(_client.LastTenantQuietHoursEnabled);
    }

    // #2895 — toggling one channel saves the WHOLE defaults object with only that field changed (§5a inline
    // save), so the category and the other channel keep their state.
    [Fact]
    public void TenantDefaultsBody_TogglingEmail_SavesEmailOff_PreservingTheOtherAxes()
    {
        _client.TenantDefaults = TenantNotificationDefaultsDto.Default;   // all axes on, quiet hours off
        var tenantId = Guid.NewGuid();
        var cut = RenderTenantDefaults(tenantId);

        // Row order: [0] Operational, [1] Email, [2] Telegram.
        cut.FindAll(".tnd-list button[role=switch]")[1].Click();

        Assert.Equal(tenantId, _client.LastSetTenantDefaultsTenantId);
        Assert.NotNull(_client.LastSetTenantDefaults);
        Assert.False(_client.LastSetTenantDefaults!.EmailEnabledByDefault);
        Assert.True(_client.LastSetTenantDefaults.OperationalEnabled);
        Assert.True(_client.LastSetTenantDefaults.TelegramEnabledByDefault);
    }

    private sealed class FakeNotificationsAdminClient : INotificationsAdminClient
    {
        public IReadOnlyList<NotificationPreferenceDto> Preferences { get; set; } = [];

        // #2678 — the person's own preferences, keyed by nothing but the person.
        public IReadOnlyList<NotificationPreferenceDto> PlatformPreferences { get; set; } = [];

        public Guid LastSetTenantId { get; private set; }
        public string LastSetRecipientId { get; private set; } = string.Empty;
        public string LastSetNotificationType { get; private set; } = string.Empty;
        public NotificationChannel LastSetChannel { get; private set; }
        public bool LastSetIsEnabled { get; private set; }

        public Guid LastPlatformSetActorId { get; private set; }
        public string LastPlatformSetNotificationType { get; private set; } = string.Empty;
        public NotificationChannel LastPlatformSetChannel { get; private set; }
        public bool LastPlatformSetIsEnabled { get; private set; }

        // #3874 — the "Last*" properties above only see the FINAL write of a toggle, and a fix for this bug
        // is expected to write more than one (primary + secondary channel). A regression test that only reads
        // "Last*" cannot tell "wrote both channels" from "wrote only the second one" — so every call is kept.
        public List<(Guid ActorId, string Type, NotificationChannel Channel, bool IsEnabled)> PlatformSetCalls { get; } = [];
        public List<(Guid TenantId, string RecipientId, string Type, NotificationChannel Channel, bool IsEnabled)> SetCalls { get; } = [];

        public Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPlatformPreferencesAsync(
            Guid actorId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>.Success(PlatformPreferences));

        public Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPlatformPreferenceAsync(
            Guid actorId, string notificationType, NotificationChannel channel, bool isEnabled, CancellationToken ct)
        {
            LastPlatformSetActorId = actorId;
            LastPlatformSetNotificationType = notificationType;
            LastPlatformSetChannel = channel;
            LastPlatformSetIsEnabled = isEnabled;
            PlatformSetCalls.Add((actorId, notificationType, channel, isEnabled));

            return Task.FromResult(NotificationsAdminResult<NotificationPreferenceDto>.Success(
                new NotificationPreferenceDto(Guid.NewGuid(), $"actor:{actorId}", notificationType, channel.ToString(), isEnabled)));
        }


        public Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetPendingAsync(Guid tenantId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<NotificationsAdminResult<NotificationDto>> RequestAsync(Guid tenantId, NotificationRequestInput input, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPreferencesAsync(
            Guid tenantId, string recipientId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>.Success(Preferences));

        public Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPreferenceAsync(
            Guid tenantId, string recipientId, string notificationType, NotificationChannel channel, bool isEnabled, CancellationToken ct)
        {
            LastSetTenantId = tenantId;
            LastSetRecipientId = recipientId;
            LastSetNotificationType = notificationType;
            LastSetChannel = channel;
            LastSetIsEnabled = isEnabled;
            SetCalls.Add((tenantId, recipientId, notificationType, channel, isEnabled));

            var dto = new NotificationPreferenceDto(Guid.NewGuid(), recipientId, notificationType, channel.ToString(), isEnabled);
            return Task.FromResult(NotificationsAdminResult<NotificationPreferenceDto>.Success(dto));
        }

        public Task<NotificationsAdminResult<int>> GetUnreadCountAsync(Guid tenantId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<NotificationsAdminResult<bool>> MarkAllReadAsync(Guid tenantId, CancellationToken ct)
            => throw new NotSupportedException();

        public Dictionary<Guid, string> StudioLogos { get; } = [];

        public Task<IReadOnlyDictionary<Guid, string>> GetStudioLogoRefsAsync(IReadOnlyCollection<Guid> tenantIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<Guid, string>>(
                tenantIds.Where(StudioLogos.ContainsKey).ToDictionary(id => id, id => StudioLogos[id]));

        public TenantNotificationDefaultsDto TenantDefaults { get; set; } = TenantNotificationDefaultsDto.Default;

        public Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> GetTenantDefaultsAsync(Guid tenantId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<TenantNotificationDefaultsDto>.Success(TenantDefaults));

        public Guid LastSetTenantDefaultsTenantId { get; private set; } = Guid.Empty;
        public TenantNotificationDefaultsDto? LastSetTenantDefaults { get; private set; }

        public Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> SetTenantDefaultsAsync(
            Guid tenantId, bool operationalEnabled, bool emailEnabledByDefault, bool telegramEnabledByDefault, CancellationToken ct)
        {
            LastSetTenantDefaultsTenantId = tenantId;
            LastSetTenantDefaults = TenantDefaults with
            {
                OperationalEnabled = operationalEnabled,
                EmailEnabledByDefault = emailEnabledByDefault,
                TelegramEnabledByDefault = telegramEnabledByDefault,
            };
            return Task.FromResult(NotificationsAdminResult<TenantNotificationDefaultsDto>.Success(LastSetTenantDefaults));
        }

        public bool? LastTenantQuietHoursEnabled { get; private set; }
        public TimeOnly LastTenantQuietHoursStart { get; private set; }

        public Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> SetTenantDefaultQuietHoursAsync(
            Guid tenantId, bool enabled, TimeOnly start, TimeOnly end, string timeZoneId, CancellationToken ct)
        {
            LastSetTenantDefaultsTenantId = tenantId;
            LastTenantQuietHoursEnabled = enabled;
            LastTenantQuietHoursStart = start;
            LastSetTenantDefaults = TenantDefaults with
            {
                QuietHoursEnabled = enabled,
                QuietHoursStart = start,
                QuietHoursEnd = end,
                QuietHoursTimeZoneId = timeZoneId,
            };
            return Task.FromResult(NotificationsAdminResult<TenantNotificationDefaultsDto>.Success(LastSetTenantDefaults));
        }

        // #2861 — quiet hours.
        public QuietHoursDto QuietHours { get; set; } = QuietHoursDto.Disabled("UTC");
        public bool? LastQuietHoursEnabled { get; private set; }
        public TimeOnly LastQuietHoursStart { get; private set; }
        public TimeOnly LastQuietHoursEnd { get; private set; }

        public Task<NotificationsAdminResult<QuietHoursDto>> GetQuietHoursAsync(
            Guid actorId, string fallbackTimeZoneId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<QuietHoursDto>.Success(QuietHours));

        public Task<NotificationsAdminResult<QuietHoursDto>> SetQuietHoursExceptionsAsync(
            Guid actorId, FlowOS.Modules.Notifications.Domain.Taxonomy.QuietHoursPassThrough passThrough, string timeZoneId, CancellationToken ct)
        {
            QuietHours = QuietHours with { PassThrough = passThrough };
            return Task.FromResult(NotificationsAdminResult<QuietHoursDto>.Success(QuietHours));
        }

        public Task<NotificationsAdminResult<QuietHoursDto>> SetQuietHoursAsync(
            Guid actorId, bool isEnabled, TimeOnly start, TimeOnly end, string timeZoneId, CancellationToken ct)
        {
            LastQuietHoursEnabled = isEnabled;
            LastQuietHoursStart = start;
            LastQuietHoursEnd = end;
            QuietHours = new QuietHoursDto(isEnabled, start, end, timeZoneId);
            return Task.FromResult(NotificationsAdminResult<QuietHoursDto>.Success(QuietHours));
        }

        // #2862 — digest cadence.
        public DigestCadence DigestCadence { get; set; } = DigestCadence.Off;
        public DigestCadence? LastSetCadence { get; private set; }

        public PushRelations Relations { get; set; } = new(false, false, false);

        public Task<PushRelations> GetPushRelationsAsync(Guid actorId, CancellationToken ct) => Task.FromResult(Relations);

        public Task<NotificationsAdminResult<DigestPreferenceDto>> GetDigestCadenceAsync(Guid actorId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<DigestPreferenceDto>.Success(new DigestPreferenceDto(DigestCadence)));

        public Task<NotificationsAdminResult<DigestPreferenceDto>> SetDigestCadenceAsync(Guid actorId, DigestCadence cadence, CancellationToken ct)
        {
            LastSetCadence = cadence;
            DigestCadence = cadence;
            return Task.FromResult(NotificationsAdminResult<DigestPreferenceDto>.Success(new DigestPreferenceDto(cadence)));
        }
    }

    // #2860 — connected vs connectable Telegram, to exercise the channel-availability gating.
    private sealed class FakeTelegram(bool connected) : FlowOS.Web.Telegram.ITelegramConnectClient
    {
        // #4514 — mutable so a test can drive AdoptAsync and observe the row re-render as connected.
        private bool _connected = connected;

        public Task<FlowOS.Web.Telegram.TelegramConnectionDto> GetAsync(Guid tenantId, Guid actorId, CancellationToken ct)
            => Task.FromResult(_connected
                ? new FlowOS.Web.Telegram.TelegramConnectionDto(true, null)
                : new FlowOS.Web.Telegram.TelegramConnectionDto(false, "https://t.me/flowos_bot?start=x"));

        public Task<bool> DisconnectAsync(Guid tenantId, Guid actorId, CancellationToken ct)
        {
            _connected = false;
            return Task.FromResult(true);
        }

        // Accepts exactly "VALIDCODE"; anything else throws the domain's dot-namespaced refusal, same
        // shape AdoptTelegramBindingHandler actually throws.
        public Task AdoptAsync(Guid tenantId, Guid actorId, string code, CancellationToken ct)
        {
            if (code != "VALIDCODE")
                throw new InvalidOperationException("telegram.binding_adoption_code.not_found");

            _connected = true;
            return Task.CompletedTask;
        }

        // #5319 — this fake's tenant-scoped connection state has nothing to say about the platform
        // binding; every fixture using it exercises a real tenant, where the row never asks this question.
        public Task<bool> HasActivePlatformBindingAsync(Guid actorId, CancellationToken ct) => Task.FromResult(false);
    }

    // #2659 — the settings page must address the recipient the SENDER uses: a studio-local CRM client.
    private sealed class FakeCrm : FlowOS.Web.CRM.ICrmAdminClient
    {
        public Task<FlowOS.Modules.CRM.Application.Queries.MergeCandidates> GetMergeCandidatesAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid startedFrom, string? searchTerm, CancellationToken cancellationToken) => Task.FromResult(FlowOS.Modules.CRM.Application.Queries.MergeCandidates.None);
        public Task<FlowOS.Modules.CRM.Application.Queries.ClientDto> MergeClientsAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid survivorId, Guid retiredId, CancellationToken cancellationToken) => throw new NotSupportedException();
        internal static Guid TenantIdValue = Guid.NewGuid();
        private readonly Guid? _clientId;
        private readonly int _additionalStudioCount;

        public FakeCrm(Guid? clientId, int additionalStudioCount = 0)
        {
            _clientId = clientId;
            _additionalStudioCount = additionalStudioCount;
        }

        internal const string TenantNameValue = "Studio Aria";

        // #5826 — additionalStudioCount mints extra (tenant, client, name) rows beyond studios[0] so a test
        // can exercise the multi-studio note without the component ever resolving preferences against them
        // (it still only ever reads studios[0], per the "one studio for now" limitation).
        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken ct)
        {
            if (_clientId is null)
                return Task.FromResult<IReadOnlyList<(TenantId, Guid, string)>>([]);

            var studios = new List<(TenantId, Guid, string)> { (new TenantId(TenantIdValue), _clientId.Value, TenantNameValue) };
            for (var i = 0; i < _additionalStudioCount; i++)
                studios.Add((new TenantId(Guid.NewGuid()), Guid.NewGuid(), $"Other Studio {i + 1}"));

            return Task.FromResult<IReadOnlyList<(TenantId, Guid, string)>>(studios);
        }

        public Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken ct)
            => Task.FromResult(_clientId is null
                ? null
                : new ClientDto(_clientId.Value, "A", "B", "a@b.c", null, "Active", true, false, null, null, DateTimeOffset.UtcNow));

        public Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId t, string? s, int p, int ps, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId t, DateTimeOffset f, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClientDto?> GetClientAsync(TenantId t, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOS.Web.CRM.ClientCardModel?> GetClientCardAsync(TenantId t, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClientDto> CreateClientAsync(TenantId t, string f, string l, string? e, string? p, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClientDto> CreateAnonymousVisitorAsync(TenantId t, string? displayLabel, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClientDto> UpdateClientAsync(TenantId t, Guid id, string f, string l, string e, string? p, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClientDto> InactivateClientAsync(TenantId t, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClientDto> ReactivateClientAsync(TenantId t, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClientDto> SetClientNoteAsync(TenantId t, Guid id, string? n, CancellationToken ct) => throw new NotSupportedException();
        public Task<string> InviteClientAsStudentAsync(TenantId t, Guid id, CancellationToken ct) => throw new NotSupportedException();
    }
}
