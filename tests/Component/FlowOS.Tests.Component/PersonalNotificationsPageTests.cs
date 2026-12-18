using System.Globalization;
using System.Security.Claims;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #2673 — THIS SUITE WAS GREEN THROUGHOUT, AND THAT IS THE POINT.
//
// The page was a permanent error screen for every student in the product, and these tests never saw it,
// because RenderPage minted a `tenant_id` claim into every principal it built — including the one whose
// display name is literally "Student". They asserted the page's behaviour GIVEN a claim, and a student
// does not have one: they do not belong to a studio, they are a client of one.
//
// So the fixture no longer offers a tenant claim at all. There is nowhere left to write one, and the case
// that broke in production — a signed-in person with an actor and no tenant — is now the DEFAULT case
// every test here runs through.
public sealed class PersonalNotificationsPageTests : FlowOSTestContext
{
    private readonly FakePersonalNotificationsClient _notificationsClient = new();
    private readonly FakeActionItemsClient _actions = new();

    public PersonalNotificationsPageTests()
    {
        Services.AddSingleton<IPersonalNotificationsClient>(_notificationsClient);
        Services.AddSingleton<IActionItemsClient>(_actions);
    }

    // The regression guard. A student holds NO tenant claim, and the page must still read their
    // notifications — the whole defect in one assertion.
    [Fact]
    public void AStudentWithNoTenantClaim_StillSeesTheirNotifications()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Telegram.ToString(), "booking.confirmed",
                $"client:{Guid.NewGuid()}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Booking confirmed", cut.Markup); // #2907 human label, not the raw title-cased key
            // Not the ErrorContent, which is what the page used to render for exactly this person.
            Assert.DoesNotContain("Something went wrong", cut.Markup);
            Assert.Equal(actorId, _notificationsClient.LastActorId);
        });
    }

    // #2907 — §8: a raw dotted template key must NEVER reach the inbox. A mapped key shows its human label
    // (asserted above); an UNMAPPED key degrades to the generic «Notification» title, not «Mystery · Unknown
    // Thing» and not the raw «mystery.unknown_thing». This is the guarantee the old FormatTemplateKey broke —
    // it title-cased whatever key it was handed, leaking the dotted vocabulary to the user.
    [Fact]
    public void AnUnmappedTemplateKey_ShowsGenericTitle_NeverTheRawDottedKey()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "mystery.unknown_thing",
                $"actor:{actorId}", "x:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Notification", cut.Markup);
            Assert.DoesNotContain("mystery", cut.Markup);
            Assert.DoesNotContain("Unknown Thing", cut.Markup);
        });
    }

    // #5502 — the RENDERED headline, end to end through the real localizer and the real component, not
    // just the resolver call in isolation: `LabelParameters` is where `NotificationDto.From` already puts
    // the booker's name, and this is the first surface that ever reads it back out.
    [Fact]
    public void ABookingHostNotification_WithABookersName_NamesThemInTheHeadline()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.host_notified",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false,
                LabelParameters: new Dictionary<string, string> { ["Name"] = "Olena", ["ClassName"] = "Yoga" })
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Olena · signed up", cut.Find(".mn-template").TextContent);
            Assert.DoesNotContain("Someone booked your class", cut.Markup);
        });
    }

    // The degrade path: a notification requested before this parameter existed, or one whose booking
    // never resolved a name, must still read exactly as it always did.
    [Fact]
    public void ABookingHostNotification_WithNoName_StillShowsTheGenericHeadline()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.host_notified",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() => Assert.Contains("Someone booked your class", cut.Markup));
    }

    // #3711 — a failed-for-good Messenger notification states WHY, in a human sentence, not just that
    // delivery to "Messenger" failed. The failure code has a real localized message, so it must appear.
    [Fact]
    public void FailedMessengerNotification_ShowsHumanReadableFailureReason()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Messenger.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Failed", DateTimeOffset.UtcNow, IsRead: false,
                WillRetry: false, FailureCode: "messenger.page_not_connected")
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("mn-delivery-reason", cut.Markup);
            Assert.DoesNotContain("messenger.page_not_connected", cut.Markup); // never the raw code (§8)
        });
    }

    // #12495 — three rows fail the same way on the same channel: the line is under the newest only, the older rows carry just their time.
    [Fact]
    public void TheSameFailureOnSeveralRows_IsSaidOnce_UnderTheNewest()
    {
        var actorId = Guid.NewGuid();
        var at = new DateTimeOffset(2099, 5, 25, 10, 0, 0, TimeSpan.Zero);
        NotificationDto Failed(string channel, int minutesAgo) => new(
            Guid.NewGuid(), channel, "booking.confirmed", $"actor:{actorId}", $"booking:{minutesAgo}{channel}", "Failed", at.AddMinutes(-minutesAgo), IsRead: false,
            WillRetry: false, FailureCode: "messenger.page_not_connected");
        _notificationsClient.NotificationsByActor[actorId] =
        [
            Failed(NotificationChannel.Messenger.ToString(), 1), Failed(NotificationChannel.Messenger.ToString(), 2), Failed(NotificationChannel.Messenger.ToString(), 3),
            Failed(NotificationChannel.Telegram.ToString(), 4),
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(4, cut.FindAll(".mn-row").Count);
            Assert.Equal(2, cut.FindAll(".mn-delivery").Count); // Messenger once (the newest row), Telegram once (its own channel)
            Assert.Equal(1, cut.FindAll(".mn-row").First().QuerySelectorAll(".mn-delivery").Length);
            Assert.Empty(cut.FindAll(".mn-row")[1].QuerySelectorAll(".mn-delivery"));
        });
    }

    // #3711 — the honest half: a failure code that predates DomainErrorCodes and isn't a registered
    // domain error (SmtpEmailSender's "smtp_transient") must render NO reason line, never the raw code.
    // Silence is the correct outcome here, not a fallback "Error: smtp_transient" string.
    [Fact]
    public void FailedNotification_WithUnmappedFailureCode_RendersNoReasonLine_NeverTheRawCode()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Failed", DateTimeOffset.UtcNow, IsRead: false,
                WillRetry: false, FailureCode: "smtp_transient")
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Not delivered via Email", cut.Markup); // the caption still renders
            Assert.DoesNotContain("mn-delivery-reason", cut.Markup);
            Assert.DoesNotContain("smtp_transient", cut.Markup);
        });
    }

    // #7212 — a card delivered everywhere says nothing about delivery, but still carries its time.
    [Fact]
    public void CardDeliveredOnEveryChannel_StatesNoDelivery_AndKeepsItsTime()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.InApp.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Sent", DateTimeOffset.UtcNow, IsRead: false,
                Deliveries:
                [
                    new NotificationDeliveryDto(NotificationChannel.Telegram.ToString(), "Sent", WillRetry: false, FailureCode: null),
                    new NotificationDeliveryDto(NotificationChannel.Email.ToString(), "Sent", WillRetry: false, FailureCode: null),
                ])
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".mn-card"));
            Assert.Empty(cut.FindAll(".mn-delivery"));
            Assert.Single(cut.FindAll(".mn-time"));
        });
    }

    // #6279 — one event carried on three channels is ONE card, and a failed channel keeps its own line,
    // first, with its reason under it. #7212 — the delivered channels state nothing.
    [Fact]
    public void OneEventOnThreeChannels_IsOneCard_WithOnlyTheFailedChannelStated()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.InApp.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Sent", DateTimeOffset.UtcNow, IsRead: false,
                Deliveries:
                [
                    new NotificationDeliveryDto(NotificationChannel.Telegram.ToString(), "Sent", WillRetry: false, FailureCode: null),
                    new NotificationDeliveryDto(NotificationChannel.Messenger.ToString(), "Failed", WillRetry: false, FailureCode: "messenger.page_not_connected"),
                    new NotificationDeliveryDto(NotificationChannel.Email.ToString(), "Sent", WillRetry: false, FailureCode: null),
                ])
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".mn-card"));
            var lines = cut.FindAll(".mn-delivery").Select(e => e.TextContent.Trim()).ToList();
            Assert.Equal(["Not delivered via Messenger"], lines);
            Assert.Single(cut.FindAll(".mn-delivery-reason"));
            Assert.Single(cut.FindAll(".mn-time"));
        });
    }

    // #6412 — a phone-only client has no address on Email at all: an EXPECTED outcome, never a failure.
    // The caption must say so without the word "delivered", and it must not merge with a Failed row.
    [Fact]
    public void AnUndeliverableNotification_ShowsNoAddressCaption_NeverPhrasedAsAFailure()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Undeliverable", DateTimeOffset.UtcNow, IsRead: false,
                WillRetry: false, FailureCode: "recipient_has_no_email")
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("No Email address on file", cut.Markup);
            Assert.DoesNotContain("Not delivered via", cut.Markup);
            Assert.DoesNotContain("delivery failed", cut.Markup);
        });
    }

    // The two states must render as SEPARATE lines even on the same card — "no address, never will be"
    // and "failed, retrying" are different facts a reader must be able to tell apart (#6412).
    [Fact]
    public void UndeliverableAndFailedChannelsOnTheSameEvent_RenderAsSeparateLines()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.InApp.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Sent", DateTimeOffset.UtcNow, IsRead: false,
                Deliveries:
                [
                    new NotificationDeliveryDto(NotificationChannel.Email.ToString(), "Undeliverable", WillRetry: false, FailureCode: "recipient_has_no_email"),
                    new NotificationDeliveryDto(NotificationChannel.Messenger.ToString(), "Failed", WillRetry: false, FailureCode: "messenger.page_not_connected"),
                ])
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            var lines = cut.FindAll(".mn-delivery").Select(e => e.TextContent.Trim()).ToList();
            Assert.Equal(["Not delivered via Messenger", "No Email address on file"], lines);
        });
    }

    // #4771 — the page used to render @notification.RequestedAtUtc.ToLocalTime(), which in Blazor Server
    // answers in the SERVER's zone, not the studio's. Both stands run UTC, so every practitioner saw the
    // host container's clock — three hours behind for Kyiv. Assert against the SAME StudioTime the page
    // now uses, not the process's own zone (TimeZoneInfo.Local), so this fails the same way the process
    // fix does rather than passing by coincidence on a CI runner that happens to already be UTC.
    [Fact]
    public void NotificationTime_RendersInStudioZone_NotTheServerProcessZone()
    {
        var actorId = Guid.NewGuid();
        var requestedAtUtc = new DateTimeOffset(2026, 8, 30, 5, 26, 0, TimeSpan.Zero);
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Telegram.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Requested", requestedAtUtc, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);

        var studioTime = Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>();
        var expected = studioTime.ToDisplay(requestedAtUtc).ToString("t", CultureInfo.CurrentCulture);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains(expected, cut.Markup);
            // The server-zone answer this used to render for the exact same instant (05:26Z rendered as
            // 05:26 when the host's TimeZoneInfo.Local is UTC, which both stands are) must not appear.
            Assert.DoesNotContain(requestedAtUtc.ToString("t", CultureInfo.CurrentCulture), cut.Markup);
        });
    }

    [Fact]
    public void Should_Render_Empty_State_When_No_Notifications()
    {
        var cut = RenderStudentPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("No notifications yet", cut.Markup));
    }

    [Fact]
    public void Should_Render_Only_The_Current_Actors_Own_Notifications()
    {
        var actorId = Guid.NewGuid();
        var otherActorId = Guid.NewGuid();

        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];
        _notificationsClient.NotificationsByActor[otherActorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "collaboration.invited",
                $"actor:{otherActorId}", "collaboration:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Booking confirmed", cut.Markup); // #2907 human label, not the raw title-cased key
            Assert.DoesNotContain("Collaboration · Invited", cut.Markup);
            Assert.Equal(actorId, _notificationsClient.LastActorId);
        });
    }

    [Fact]
    public void MarkAllRead_InvokesClient_AndReloads()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.Contains("Mark all read", cut.Markup));

        cut.Find("button.mn-mark-all").Click();

        cut.WaitForAssertion(() => Assert.True(_notificationsClient.MarkReadCalled));
    }

    // #4760 — the button was gated on "the list is non-empty", so it survived its own completion: every row
    // stays on screen after a mark-all, and a control that stays lit is the page saying nothing happened.
    // The list assertion is the positive half — without it this passes for any reason the button could be
    // missing, including a page that failed to render at all.
    [Fact]
    public void MarkAllRead_Button_IsAbsent_WhenEverythingIsAlreadyRead()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: true)
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".mn-card"));
            Assert.Empty(cut.FindAll("button.mn-mark-all"));
        });
    }

    // D52-K5e (#9772): «Прочитати все» is ONE action — the phone's «Дії» column and the head's round key from 1024 px draw it. With nothing unread it is inactive and STAYS (K5b: a key that vanishes moves the others).
    [Fact]
    public async Task MarkAllRead_IsOneActionOfTheDock_ActiveWithUnread_AndInactiveButNotAbsentWithout()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed", $"actor:{actorId}", "booking:1", "Requested", new DateTimeOffset(2026, 11, 7, 12, 0, 0, TimeSpan.Zero), IsRead: false),
        ];

        var cut = RenderStudentPage(actorId);
        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellActionsState>();

        cut.WaitForAssertion(() =>
        {
            var action = Assert.Single(dock.Current!.Actions);
            Assert.Equal("Mark all read", action.Label);
            Assert.Equal("Read", action.HeadLabel);
            Assert.False(action.Disabled);
        });

        await cut.InvokeAsync(() => dock.Current!.Actions[0].OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.True(_notificationsClient.MarkReadCalled);
            // The positive half: the action is still there, and it is the DISABLED one.
            var action = Assert.Single(dock.Current!.Actions);
            Assert.True(action.Disabled);
            var head = Assert.Single(cut.FindAll(".fha button.fha-cell"));
            Assert.NotNull(head.GetAttribute("disabled"));
        });
    }

    [Fact]
    public void TheDockAction_IsWithdrawn_WhenThePageIsLeft()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] = [];
        var cut = RenderStudentPage(actorId);
        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellActionsState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));

        cut.FindComponent<FlowOS.Web.Components.Pages.Notifications.NotificationsPage>().Instance.Dispose();

        Assert.Null(dock.Current);
    }

    // The closure itself, end to end: press it and it leaves. This is the assertion the reporter was making
    // in reverse — they pressed it and it stayed.
    [Fact]
    public void MarkAllRead_Button_LeavesAfterItsOwnClick()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.mn-mark-all")));

        cut.Find("button.mn-mark-all").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".mn-card"));
            Assert.Empty(cut.FindAll("button.mn-mark-all"));
        });
    }

    // #2864 — tapping a card marks THAT notification read (server-scoped) and deep-links to the surface its
    // subject lives on (booking.confirmed → /me/feed, «Актуальне» — #2907/#2903).
    [Fact]
    public void TappingACard_MarksItRead_AndDeepLinksToTheSubjectSurface()
    {
        var actorId = Guid.NewGuid();
        var notificationId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                notificationId, NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mn-card-open")));

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.Find("button.mn-card-open").Click();
        OpenTheTargetByItsKey(cut, nav);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains(notificationId, _notificationsClient.MarkedOneIds);
            Assert.EndsWith("/me/feed", nav.Uri); // #2907/#2903 — booking deep-links land on «Актуальне» in the feed
        });
    }

    // D52-N13 (boards InboxWhatsNew, WhatsNewSheet): a release note is a row with the sign ✦ and «Що нового · змін: N»; its sheet lists the changes.
    [Fact]
    public void AReleaseNote_IsARowWithTheSign_AndItsSheetListsTheChanges()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.InApp.ToString(), "platform.release_published",
                $"actor:{actorId}", "2026-w46", "Requested", new DateTimeOffset(2026, 11, 9, 8, 0, 0, TimeSpan.Zero), IsRead: false,
                TargetRoute: "/me/whats-new",
                LabelParameters: new Dictionary<string, string> { ["Count"] = "2", ["Changes"] = "studio\tImport of the schedule\nclient\tHow did it go?" })
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mn-card-open")));

        Assert.Equal("✦", cut.Find(".mn-glyph").TextContent.Trim());
        Assert.Contains("2", cut.Find(".mn-template").TextContent);

        cut.Find("button.mn-card-open").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll(".edp-row").Count);
            Assert.Contains("Import of the schedule", cut.Find(".edp-facts").TextContent);
        });
    }

    // #4135 — the same tap on a HOST-addressed card. NotificationTargetTests proves the resolver returns
    // the group route; this proves the page actually navigates there, which is a different claim: before
    // #4135 the resolver returned null for every host key and this tap did nothing at all, and no test
    // above would have noticed — the one that exists asserts a STUDENT key.
    //
    // A payment key: its destination comes from the KEY, because the payment pair has a single recipient
    // class. The three `booking.host_*` keys do not, and take their destination from the row instead —
    // the test below this one.
    [Fact]
    public void TappingAHostCard_DeepLinksToTheStudioCell_NotTheStudentFeed()
    {
        var actorId = Guid.NewGuid();
        var notificationId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                notificationId, NotificationChannel.Email.ToString(), "payment.host_received",
                $"actor:{actorId}", "order:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mn-card-open")));

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.Find("button.mn-card-open").Click();
        OpenTheTargetByItsKey(cut, nav);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains(notificationId, _notificationsClient.MarkedOneIds);
            Assert.EndsWith($"/me/feed?group={FeedGroupPolicy.PaymentsId}", nav.Uri);
        });
    }

    // D52-T1 / D52-E8: a payment row is «хто» + the action, with no dash and no colon; the detail carries the class, the amount, the way and the person, and ends in «Сховати» + the target key.
    [Fact]
    public void APaymentRow_SaysWhoAndWhat_AndItsDetailCarriesEveryFactTheEventHas()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "payment.host_received",
                $"actor:{actorId}", "order:1", "Requested", new DateTimeOffset(2026, 11, 11, 10, 0, 0, TimeSpan.Zero), IsRead: false,
                LabelParameters: new Dictionary<string, string> { ["Name"] = "Ірина М.", ["Price"] = "300 ₴", ["Method"] = "card", ["ClassName"] = "Ранкова хатха" })
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mn-card-open")));
        Assert.Equal("Ірина М.", cut.Find(".mn-template .mn-who").TextContent);
        Assert.Equal("Ірина М. · paid", cut.Find(".mn-template").TextContent);
        Assert.DoesNotContain("—", cut.Find(".mn-template").TextContent);
        Assert.DoesNotContain(":", cut.Find(".mn-template").TextContent);

        cut.Find("button.mn-card-open").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=event-detail]")));
        var detail = cut.Find("[data-testid=event-detail]").TextContent;
        Assert.Contains("Ірина М. · paid", detail);
        Assert.Contains("“Ранкова хатха” has arrived — 300 ₴ by card.", detail);
        // #10171: the board labels the class row «Заняття» (EventDetail.Fact.Class), not «Що» (the unpaid-booking sheet's own word).
        Assert.Matches(@"Class\s*Ранкова хатха", detail);
        Assert.DoesNotContain("What", detail);
        Assert.Contains("Amount", detail);
        Assert.Contains("Method", detail);
        Assert.Contains("Who", detail);
        Assert.DoesNotContain(">Close<", cut.Markup);
    }

    // #4139 — a host-addressed BOOKING card navigates to the destination its own row carries, and the two
    // recipients of the identical template key go to different places. That is the whole claim: the page
    // reads the row, not the key, and a resolver that went back to reading the key would send the
    // collaborating instructor to a tenant-scoped cell showing their OWN studio's bookings.
    [Theory]
    [InlineData("/practitioner/schedule")]
    [InlineData("/me/feed?group=bookings")]
    public void TappingABookingHostCard_DeepLinksToTheDestinationTheRowCarries(string storedTarget)
    {
        var actorId = Guid.NewGuid();
        var notificationId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                notificationId, NotificationChannel.Email.ToString(), "booking.host_notified",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false,
                TargetRoute: storedTarget)
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mn-card-open")));

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.Find("button.mn-card-open").Click();
        OpenTheTargetByItsKey(cut, nav);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains(notificationId, _notificationsClient.MarkedOneIds);
            Assert.EndsWith(storedTarget, nav.Uri);
        });
    }

    // D52-E8 / #10171: the main key of a class event reads «До заняття», and a host's payment opens its booking (a bookings-group target, not /me/event) — so the label follows the class the event names, not the shape of the route. The control: the same event without a class keeps «Відкрити».
    [Theory]
    [InlineData("Ранкова хатха", "To the class")]
    [InlineData(null, "Open")]
    public void APaymentDetailsMainKey_NamesTheClassWhenTheEventHasOne(string? className, string expectedKey)
    {
        var actorId = Guid.NewGuid();
        var parameters = new Dictionary<string, string> { ["Name"] = "Ірина М.", ["Price"] = "300 ₴" };
        if (className is not null)
            parameters["ClassName"] = className;
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "payment.host_received",
                $"actor:{actorId}", "order:1", "Requested", new DateTimeOffset(2026, 11, 11, 10, 0, 0, TimeSpan.Zero), IsRead: false,
                TargetRoute: "/me/feed?group=bookings&item=" + Guid.NewGuid(), LabelParameters: parameters)
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mn-card-open")));
        cut.Find("button.mn-card-open").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=event-detail]")));
        Assert.Contains(expectedKey, cut.Markup);
        Assert.Equal(className is not null, cut.Markup.Contains("To the class", StringComparison.Ordinal));
    }

    // D52-X45 (#11646, board EventDetailRental): «Оренду підтверджено» offers «Створити заняття» and opens the prefilled wizard while the rented time is ahead; with the time begun,
    // the key reads «Відкрити» and leads to the rented spaces.
    [Theory]
    [InlineData(60, true)]
    [InlineData(-60, false)]
    public void AConfirmedRental_OpensTheClassOfItsTime_OnlyWhileItCanStillBeMade(int minutesToStart, bool createsClass)
    {
        var now = new DateTimeOffset(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);
        Services.AddSingleton<TimeProvider>(new FixedClock(now));

        var actorId = Guid.NewGuid();
        var wizard = FlowOS.Web.Scheduling.HallRentalPrefill.Href(Guid.NewGuid(), Guid.NewGuid(), now.AddMinutes(minutesToStart), 90);
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.InApp.ToString(), HallRentalConfirmedNotificationHandler.TemplateKey,
                $"actor:{actorId}", "rental:1", "Sent", now.AddHours(-2), IsRead: false, TargetRoute: wizard)
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mn-card-open")));
        var nav = Services.GetRequiredService<NavigationManager>();
        cut.Find("button.mn-card-open").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=event-detail]")));

        Assert.Equal(createsClass, cut.Markup.Contains("Create the class", StringComparison.Ordinal));

        OpenTheTargetByItsKey(cut, nav);

        cut.WaitForAssertion(() => Assert.EndsWith(createsClass ? wizard : HallRentalConfirmedNotificationHandler.SpacesRoute, nav.Uri));
    }

    // #13163 (board EventDetailRentalDeclined): «Оренду відхилено» offers «Find a hall» and leads to the search, not to a class that cannot be made.
    [Fact]
    public void ARefusedRental_OffersTheSearchForAnotherHall_AsItsMainKey()
    {
        var now = new DateTimeOffset(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);
        Services.AddSingleton<TimeProvider>(new FixedClock(now));

        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.InApp.ToString(), HallRentalDeclinedNotificationHandler.TemplateKey,
                $"actor:{actorId}", "rental:2", "Sent", now.AddHours(-2), IsRead: false, TargetRoute: HallRentalDeclinedNotificationHandler.FindHallRoute)
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mn-card-open")));
        var nav = Services.GetRequiredService<NavigationManager>();
        cut.Find("button.mn-card-open").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=event-detail]")));

        Assert.Contains("Find a hall", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Create the class", cut.Markup, StringComparison.Ordinal);

        OpenTheTargetByItsKey(cut, nav);

        cut.WaitForAssertion(() => Assert.EndsWith(HallRentalDeclinedNotificationHandler.FindHallRoute, nav.Uri));
    }

    // The control for the pair above, and the reason they are not enough on their own: the SAME key with
    // no stored target — every such row written before #4139 — must still not navigate. Without this, a
    // page that had quietly gone back to the `Contains("booking")` catch-all would pass both cases above
    // (it would navigate to the stored route by coincidence of it being asked first) and land a studio on
    // «Актуальне» for every legacy row, which is #4132 exactly.
    [Fact]
    public void TappingABookingHostCard_WithNoStoredDestination_DoesNotNavigate()
    {
        var actorId = Guid.NewGuid();
        var notificationId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                notificationId, NotificationChannel.Email.ToString(), "booking.host_notified",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mn-card-open")));

        var nav = Services.GetRequiredService<NavigationManager>();
        var before = nav.Uri;
        cut.Find("button.mn-card-open").Click();
        OpenTheTargetByItsKey(cut, nav);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains(notificationId, _notificationsClient.MarkedOneIds);
            Assert.Equal(before, nav.Uri);
        });
    }

    // #10143 (boards Inbox, InboxDelivery): money that arrived is an offer — a green mark; a booking is neutral.
    [Fact]
    public void ThePaymentMark_IsAnOffer_AndABookingMarkIsNeutral()
    {
        var actorId = Guid.NewGuid();
        var moment = new DateTimeOffset(2026, 11, 11, 9, 0, 0, TimeSpan.Zero);
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "payment.host_received",
                $"actor:{actorId}", "payment:1", "Requested", moment, IsRead: false),
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:2", "Requested", moment.AddMinutes(-5), IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".mn-mark").Count));
        var tones = cut.FindAll(".mn-mark").Select(m => m.ClassList.Single(c => c.StartsWith("mn-mark--"))).ToArray();
        Assert.Equal(["mn-mark--offer", "mn-mark--neutral"], tones);
    }

    // D14 (boards Inbox / InboxDark): unread is a DOT ON THE TYPE MARK — not a control of its own and not a heavier weight. Reading without opening is the swipe's «Прочитано»; the dot goes with the
    // read state.
    [Fact]
    public void UnreadIsADotOnTheMark_NotAControl_AndGoesWhenEverythingIsRead()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".mn-mark .mn-new")));
        Assert.Empty(cut.FindAll("button.mn-card-mark"));

        cut.Find("button.mn-mark-all").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".mn-new")));
    }

    // The history is one list of three sources (D14): the notifications, the actions still open — with their tinted pill — and the closed ones as informational rows with no pill.
    [Fact]
    public void ALiveAction_CarriesItsPill_AndAClosedActionIsAnInformationalRowWithout()
    {
        var actorId = Guid.NewGuid();
        _actions.Open = [ActionRow(ActionItemType.MarkAttendance, "Ранкова хатха", slot: Guid.NewGuid())];
        _actions.Closed = [ActionRow(ActionItemType.TakeSeat, "Mat Pilates", slot: Guid.NewGuid(), closed: true)];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            var live = cut.Find(".mn-row--action");
            Assert.Contains("Ранкова хатха", live.TextContent);
            Assert.Single(live.QuerySelectorAll(".mn-pill"));

            var done = cut.Find(".mn-row--closed");
            Assert.Contains("Mat Pilates", done.TextContent);
            Assert.Empty(done.QuerySelectorAll(".mn-pill"));
        });
    }

    // D52-E8: the tap on a row opens the detail first, and the class page is reached only by its key — a tap that navigated at once is the defect.
    private static void OpenTheTargetByItsKey(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, NavigationManager nav)
    {
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=event-detail]")));
        Assert.DoesNotContain("/me/event/", nav.Uri);
        cut.FindAll(".fpa-key").Last().Click();
    }

    [Fact]
    public void TappingALiveClassAction_OpensItsDetail_AndTheClassOnlyByTheKey()
    {
        var actorId = Guid.NewGuid();
        var slot = Guid.NewGuid();
        _actions.Open = [ActionRow(ActionItemType.MarkAttendance, "Ранкова хатха", slot)];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mn-row--action button")));
        var nav = Services.GetRequiredService<NavigationManager>();

        cut.Find(".mn-row--action button").Click();

        cut.WaitForAssertion(() => Assert.Contains("Ранкова хатха", cut.Find("[data-testid=event-detail]").TextContent));
        Assert.DoesNotContain("/me/event/", nav.Uri);

        cut.FindAll(".fpa-key").Last().Click();

        Assert.EndsWith($"/me/event/{slot}", nav.Uri);
    }

    // D52-T1 (#11005): a closed row is one sentence of what was done, and what it concerned on the line under it — never «<open title> — done».
    [Fact]
    public void AClosedAction_SaysWhatWasDone_AndWhatItConcerned_WithNoDash()
    {
        var actorId = Guid.NewGuid();
        var slot = Guid.NewGuid();
        _actions.Closed = [ActionRow(ActionItemType.TakeSeat, "Mat Pilates", slot, closed: true)];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mn-row--closed")));

        var names = cut.Find(".mn-row--closed .mn-what").Children.Select(c => c.TextContent.Trim()).ToArray();
        Assert.Equal(["Seat taken", "Mat Pilates"], names);
        Assert.DoesNotContain("—", cut.Find(".mn-row--closed").TextContent);

        cut.Find(".mn-row--closed button").Click();
        cut.WaitForAssertion(() =>
        {
            var detail = cut.Find("[data-testid=event-detail]").TextContent;
            Assert.Contains("Seat taken", detail);
            Assert.Contains("Mat Pilates", detail);
            Assert.DoesNotContain("—", detail);
        });
    }

    [Fact]
    public void AnAlarmThatPassed_IsClosedWithItsSpaceAndWhenItBegan_NotWithTheOpenTitle()
    {
        var actorId = Guid.NewGuid();
        var since = new DateTimeOffset(2026, 11, 20, 12, 5, 0, TimeSpan.Zero);
        var closedAt = since + FlowOS.Web.Scheduling.AlarmConsumerSweeper.UnendedAfter + TimeSpan.FromMinutes(20);
        var item = new ActionItemDto(
            Guid.NewGuid(), ActionItemType.AlarmUnended, ActionItemSubjectKind.Space, Guid.NewGuid(), null,
            since + FlowOS.Web.Scheduling.AlarmConsumerSweeper.UnendedAfter, null, ActionItemStatus.Done, closedAt, true, null);
        _actions.Closed = [new ActionItemRow(item, "Відбій не надійшов", null, Note: "Простір Дихання")];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mn-row--closed")));

        var studioTime = Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>();
        var names = cut.Find(".mn-row--closed .mn-what").Children.Select(c => c.TextContent.Trim()).ToArray();
        Assert.Equal(["The all-clear came", $"Простір Дихання · alarm from {studioTime.ToDisplay(since):HH:mm}"], names);
        Assert.DoesNotContain("Відбій не надійшов", cut.Find(".mn-row--closed").TextContent);
    }

    [Fact]
    public void TappingAClosedAction_OpensItsDetail_WithTheFullTextAndTheClassKey()
    {
        var actorId = Guid.NewGuid();
        var slot = Guid.NewGuid();
        _actions.Closed = [ActionRow(ActionItemType.TakeSeat, "Mat Pilates", slot, closed: true)];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mn-row--closed button")));

        cut.Find(".mn-row--closed button").Click();

        cut.WaitForAssertion(() =>
        {
            var detail = cut.Find("[data-testid=event-detail]");
            Assert.Contains("Mat Pilates", detail.TextContent);
        });

        cut.FindAll(".fpa-key").Last().Click();

        Assert.EndsWith($"/me/event/{slot}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // #11704 (D52-P1) — «Прийняти оплату» of the unpaid row hands over to the class at the PAY STEP of that booking, not to the class alone: where the class sheet draws no payment key of its own (a rented class with
    // the release flag off) the class alone leads nowhere.
    [Fact]
    public void AcceptingFromTheUnpaidRow_OpensTheClassAtThePayStepOfThatBooking()
    {
        var slot = Guid.NewGuid();
        var booking = Guid.NewGuid();
        var row = ActionRow(ActionItemType.PaymentAwaiting, "Mat Pilates", slot);
        _actions.Open = [row with { Item = row.Item with { SubjectKind = ActionItemSubjectKind.Booking, SubjectId = booking, TenantId = Guid.NewGuid() } }];
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IHostPaymentClient>());

        var cut = RenderStudentPage(Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mn-row--action button")));
        cut.Find(".mn-row--action button").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ubs")));

        cut.FindAll(".fpa-key").Last().Click();

        cut.WaitForAssertion(() => Assert.EndsWith($"/me/feed?event={slot}&pay={booking}", Services.GetRequiredService<NavigationManager>().Uri));
    }

    [Fact]
    public void TappingAnInformationalEvent_OpensItsDetail_WithTheEventsOwnText_AndMarksItRead()
    {
        var actorId = Guid.NewGuid();
        var notificationId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                notificationId, NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Requested", new DateTimeOffset(2026, 11, 7, 10, 0, 0, TimeSpan.Zero), IsRead: false,
                LabelParameters: new Dictionary<string, string> { ["ClassName"] = "Ранкова хатха" })
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mn-card-open")));

        cut.Find("button.mn-card-open").Click();

        cut.WaitForAssertion(() =>
        {
            var detail = cut.Find("[data-testid=event-detail]");
            Assert.Contains("Ранкова хатха", detail.TextContent);
            Assert.NotEmpty(detail.QuerySelectorAll(".edp-body"));
            Assert.Contains(notificationId, _notificationsClient.MarkedOneIds);
        });
    }

    // A subject that leads to no class (a payment, a hall request) says what it is and is not a control (#7311 slice 2).
    [Fact]
    public void ALiveActionWithNoClass_IsNotAControl()
    {
        var actorId = Guid.NewGuid();
        _actions.Open = [ActionRow(ActionItemType.HallRentalRequest, "Зала А", slot: null)];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            var row = cut.Find(".mn-row--static");
            Assert.Contains("Зала А", row.TextContent);
            Assert.Empty(row.QuerySelectorAll("button"));
        });
    }

    // The actions are an addition to the history, not the history: a failed read of them leaves the notifications on the page.
    [Fact]
    public void WhenTheActionsFailToRead_TheNotificationsAreStillShown()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Telegram.ToString(), "booking.confirmed",
                $"client:{Guid.NewGuid()}", "booking:1", "Requested", ComingUpUtc(), IsRead: false)
        ];
        _actions.Fail = true;

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Booking confirmed", cut.Markup);
            Assert.DoesNotContain("Something went wrong", cut.Markup);
        });
    }

    // Each day is named and dated (boards Inbox, DeskEvents): «Сьогодні · пн, 12 жовтня».
    [Fact]
    public void TodayIsNamedAndDated()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Telegram.ToString(), "booking.confirmed",
                $"client:{Guid.NewGuid()}", "booking:1", "Requested", ComingUpUtc(), IsRead: true)
        ];

        var cut = RenderStudentPage(actorId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".mn-day-heading .mn-day-date")));
    }

    // Every instant is inside today's studio day (ComingUpUtc), so the row lands under «Сьогодні» whatever hour the suite runs at.
    private ActionItemRow ActionRow(ActionItemType type, string title, Guid? slot, bool closed = false)
    {
        var at = ComingUpUtc();
        return new(new ActionItemDto(
                Guid.NewGuid(), type, slot is null ? ActionItemSubjectKind.HallRentalRequest : ActionItemSubjectKind.Slot, slot ?? Guid.NewGuid(), null,
                at, at, closed ? ActionItemStatus.Done : ActionItemStatus.Open, closed ? at : null, false, null),
            title, slot);
    }

    // #8468 — a notification that arrives while the list is open shows up without leaving the page.
    [Fact]
    public async Task ANotificationArrivingWhileTheListIsOpen_AppearsOnItsInboxChangedSignal()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("div.mn-card")));

        _notificationsClient.NotificationsByActor[actorId] =
        [
            .. _notificationsClient.NotificationsByActor[actorId],
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.host_notified",
                $"actor:{actorId}", "booking:2", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        await LiveBroker.PublishAsync(
            FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignalScope.ForActor(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(actorId)),
            new FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignal(FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignalKind.InboxChanged, Guid.NewGuid()),
            CancellationToken.None);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("div.mn-card").Count));
    }

    // A signal whose re-read fails must not turn a list the person is reading into the error screen.
    [Fact]
    public async Task AFailedReReadOnASignal_KeepsTheListThatWasShown()
    {
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("div.mn-card")));

        _notificationsClient.FailReads = true;
        await LiveBroker.PublishAsync(
            FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignalScope.ForActor(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(actorId)),
            new FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignal(FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignalKind.InboxChanged, Guid.NewGuid()),
            CancellationToken.None);

        cut.WaitForAssertion(() => Assert.True(_notificationsClient.ReadsAfterFailureWasSet > 0));
        Assert.Single(cut.FindAll("div.mn-card"));
        Assert.DoesNotContain("Something went wrong", cut.Markup);
    }

    // A signed-in person with an actor and NO tenant — i.e. every student in the product. There is
    // deliberately no overload that adds a tenant claim: the page must not be able to depend on one again.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderStudentPage(Guid actorId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Student"),
            new Claim("platform_actor_id", actorId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        // The page listens for THIS person's signals, so the circuit must know who is signed in.
        Services.AddSingleton(new FlowOS.Web.LiveSignals.CircuitLiveSignals(
            LiveBroker, new FixedAuthStateProvider(authState),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<FlowOS.Web.LiveSignals.CircuitLiveSignals>.Instance));

        // This suite is about «Події», the notification list: the page the bell opens (DEC-389, #9140).
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/notifications");

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FlowOS.Web.Components.Pages.Notifications.NotificationsPage>());
    }

    private sealed class FakePersonalNotificationsClient : IPersonalNotificationsClient
    {
        public Dictionary<Guid, IReadOnlyList<NotificationDto>> NotificationsByActor { get; } = [];
        public bool MarkReadCalled { get; private set; }
        public Guid? LastActorId { get; private set; }
        public List<Guid> MarkedOneIds { get; } = [];
        public bool FailReads { get; set; }
        public int ReadsAfterFailureWasSet { get; private set; }

        public Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetMyNotificationsAsync(
            Guid actorId, CancellationToken cancellationToken)
        {
            LastActorId = actorId;
            if (FailReads)
            {
                ReadsAfterFailureWasSet++;
                throw new InvalidOperationException("read failed");
            }

            NotificationsByActor.TryGetValue(actorId, out var notifications);

            return Task.FromResult(
                NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success(notifications ?? []));
        }

        public Task<NotificationsAdminResult<int>> GetMyUnreadCountAsync(
            Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult(NotificationsAdminResult<int>.Success(0));

        public Task<NotificationsAdminResult<bool>> MarkMyNotificationsReadAsync(
            Guid actorId, CancellationToken cancellationToken)
        {
            MarkReadCalled = true;

            // #4760 — the fake now MIRRORS the server: mark-all really flips the rows, verified against a
            // live click (68 unread → 68 read in the DOM and 68 rows flipped in the database). A fake that
            // recorded the call and left the data unread could never have shown the page's actual defect,
            // because the button's condition was evaluated against state the fake refused to change.
            if (NotificationsByActor.TryGetValue(actorId, out var current))
                NotificationsByActor[actorId] = [.. current.Select(n => n with { IsRead = true })];

            return Task.FromResult(NotificationsAdminResult<bool>.Success(true));
        }

        public Task<NotificationsAdminResult<bool>> MarkOneReadAsync(
            Guid actorId, Guid notificationId, CancellationToken cancellationToken)
        {
            LastActorId = actorId;
            MarkedOneIds.Add(notificationId);
            return Task.FromResult(NotificationsAdminResult<bool>.Success(true));
        }
    }

    private sealed class FakeActionItemsClient : IActionItemsClient
    {
        public IReadOnlyList<ActionItemRow> Open { get; set; } = [];
        public IReadOnlyList<ActionItemRow> Closed { get; set; } = [];
        public bool Fail { get; set; }

        public Task<IReadOnlyList<ActionItemRow>> GetOpenAsync(Guid actorId, CancellationToken cancellationToken)
            => Fail ? throw new InvalidOperationException("read failed") : Task.FromResult(Open);

        public Task<IReadOnlyList<ActionItemRow>> GetClosedAsync(Guid actorId, int take, CancellationToken cancellationToken)
            => Fail ? throw new InvalidOperationException("read failed") : Task.FromResult(Closed);

        public Task<bool> DismissAsync(Guid actorId, Guid itemId, CancellationToken cancellationToken) => Task.FromResult(false);
    }
}
