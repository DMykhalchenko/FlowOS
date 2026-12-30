using System.Globalization;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Email;
using FlowOS.Web.Notifications;
using FlowOS.Web.Notifications.Letter;
using Xunit;

namespace FlowOS.Tests.Component;

// #4124 — the EmailLetter shell (docs/ui/components/EmailLetter/spec.md, component-canon.md §14).
//
// These tests exist because almost nothing else can see this markup. It is a string that leaves the process
// and is rendered by software we do not run: no bUnit, no CSP guard, no screenshot. The canon's own rules —
// no `var()`, no flexbox, tables for layout, the CTA's exact token pair — are enforceable HERE and nowhere
// else in the build.
public sealed class EmailLetterComposerTests
{
    private const string BaseUrl = TestEmailLetterComposer.BaseUrl;

    // ── The map holds against the catalogue ────────────────────────────────────────────────────────────

    // In-app-only keys carry no `Email.*` resx and must have no email mood: the six nudges (#2876) and the
    // five feedback submitter status notes (#6977 — anonymous→email is deferred, so these reach only opted-in
    // authenticated submitters in-app; Released is the released-leg terminal note). Resolving one for email
    // throws `notification.email_template_missing`, which is correct, not a gap. Every OTHER registered key is
    // email-deliverable and must carry a mood.
    private static bool IsInAppOnly(string key) =>
        key.StartsWith("nudge.", StringComparison.Ordinal)
        || key is FeedbackNotificationTemplateKeys.Received
               or FeedbackNotificationTemplateKeys.InProgress
               or FeedbackNotificationTemplateKeys.IssueCreated
               or FeedbackNotificationTemplateKeys.Reviewed
               or FeedbackNotificationTemplateKeys.Released
               // #6976 — the role-scoped release note is in-app only: a "what's new" nudge carries no
               // Email.* resx and must never resolve an email mood (an emailed changelog ping is out of scope).
               // #11645 — the confirmed-rental note to the teacher is in-app only: they asked for the rental, so an emailed fact is not owed.
               or HallRentalConfirmedNotificationHandler.TemplateKey
               or HallRentalDeclinedNotificationHandler.TemplateKey
               or ReleaseNotificationTemplateKeys.ReleasePublished
               // #7422 — the teacher's hosting-request outcome notes are in-app only: the teacher sees the
               // state in their own list, and an emailed outcome is #7431's call, not this slice's.
               or SlotHostingNotificationTemplateKeys.Confirmed
               or SlotHostingNotificationTemplateKeys.Declined
               or SlotHostingNotificationTemplateKeys.Expired
               // #9279 / DEC-394 — the teacher's two quiet rows about an invitation are in-app only: the answer is read in «Події», nothing is emailed.
               or BookingInvitationDeclinedNotificationHandler.Key
               or BookingInvitationExpiredNotificationHandler.Key
               // D52-X69 item 5 (#12188) — the space's two quiet rows about a proposal to move a person are in-app only, like the invitation's.
               or BookingTransferDeclinedNotificationHandler.Key
               or BookingTransferExpiredNotificationHandler.Key
               // #7677 (D50-S4) — the low-attendance warning is in-app only on this layer.
               or FlowOS.Web.Scheduling.LowAttendanceWarningSweeper.TemplateKey
               // #7786 (D50-S2) — the queue of a cancelled class is told in the app only.
               or WaitlistClassCancelledNotificationHandler.TemplateKey
               // #9400 — the message push is Web Push only (D22-M1: a message is not one of the mandatory letters). Its Email.* resx is the push's own title and line,
               // read through the shared template resolver, never an email.
               or ConversationMessagePushHandler.Key
               // #9400 — the team-chat mention push is Web Push only as well; its Email.* resx is the push's own title and line.
               or TeamMentionPushHandler.Key
               // #9400 — and the «усі» push of a team message.
               or TeamMessagePushHandler.Key
               // D49-D7a / #9546 — the teacher's notice that an operator took an own discipline down is in-app only: the reason is the operator's words about the page, and an e-mail is the owner's call.
               or OwnDisciplineTakenDownNotificationHandler.TemplateKey
               // D52-X39e (#11551) — the buyer's notice that their gift was activated is «Інфо»: in the app only.
               or MembershipGiftActivatedNotificationHandler.TemplateKey
               or MembershipGiftIssuedNotificationHandler.TemplateKey
               // #13818 — a discount from a reward rule is «Інфо»: in the app only.
               or RewardDiscountGrantedNotificationHandler.TemplateKey
               or TeacherGiftLapsedNotificationHandler.TemplateKey
               // D52-X73 п. 1 (#12415) — the bank returned more than was asked: one line in «Події», no letter.
               or PaymentRefundOverpaidNotificationHandler.TemplateKey
               // D52-X63d (#12156) — the switch «Запити просторів» holds a row in «Потребує дії», no letter: no push is sent for it yet and no e-mail ever.
               or PushSettingsCatalog.SpaceSeekKey;

    // The one that fails when someone adds a notification and not a mood. A letter with no mood does not
    // break — it silently falls back to plain text, which is exactly the shape of failure nobody notices.
    [Fact]
    public void EveryRegisteredNotificationKey_ExceptInAppOnly_HasAMood()
    {
        var unmapped = NotificationTaxonomy.RegisteredKeys
            .Where(key => !IsInAppOnly(key))
            .Where(key => !EmailLetterMoodMap.TryResolveMood(key, out _))
            .ToArray();

        Assert.Empty(unmapped);
    }

    // The control for the assertion above: it would also pass if the map answered a mood for EVERYTHING.
    // The in-app-only keys carry no `Email.*` resx entry at all; resolving one for email throws
    // `notification.email_template_missing`, which is correct and not a gap to fill.
    [Fact]
    public void InAppOnlyKeys_HaveNoMood()
    {
        var inAppOnly = NotificationTaxonomy.RegisteredKeys
            .Where(IsInAppOnly)
            .ToArray();

        Assert.NotEmpty(inAppOnly);
        Assert.All(inAppOnly, key => Assert.False(EmailLetterMoodMap.TryResolveMood(key, out _)));
    }

    // The other direction: a mood for a key the product does not send is a letter nobody receives, and it
    // would sit in the map looking like coverage. The auth keys (the two account mails and the phone-claim letter, DEC-365) are the sanctioned exception — they are
    // resx prefixes in PublicResource and never pass through the notification pipeline at all.
    [Fact]
    public void EveryMappedKey_IsEitherRegisteredOrOneOfTheAuthMails()
    {
        var stray = EmailLetterMoodMap.MappedKeys
            .Where(key => key is not (EmailLetterMoodMap.PasswordResetKey or EmailLetterMoodMap.ConfirmEmailKey or EmailLetterMoodMap.PhoneClaimKey))
            .Where(key => !NotificationTaxonomy.IsRegistered(key))
            .ToArray();

        Assert.Empty(stray);
    }

    [Fact]
    public void UnmappedKey_ComposesNoLetter_SoThePlainTextMessageIsUnchanged() =>
        Assert.Null(Composer().Compose("something.nobody.registered", "Subject", "Body"));

    // Both the wordmark and the button need an ABSOLUTE url, and a background worker has no request to take
    // one from. Rather than emit a relative `src` — a broken-image box and a dead link — the letter is not
    // built at all and the message goes out as the plain text it always was.
    [Fact]
    public void NoConfiguredBaseUrl_ComposesNoLetter() =>
        Assert.Null(Composer(baseUrl: null).Compose("booking.confirmed", "Subject", "Body"));

    // THE PRODUCTION CASE, and the one a null check misses. Both deploy composes declare
    // `Account__BaseUrl: ${Account__BaseUrl:-}`, so on a host whose .env does not set it — prod, per
    // deploy/flowos/prod/README.md — the variable exists in the container with an EMPTY value, which .NET
    // surfaces as "" and not null. `??` selects the empty string, never reaches Seo:BaseUrl, and drops the
    // HTML half of every letter in that deployment while logging that nothing is configured.
    //
    // Staging could not have shown this: staging sets Account__BaseUrl.
    [Fact]
    public void EmptyAccountBaseUrl_FallsThroughToSeoBaseUrl_RatherThanDisablingEveryLetter()
    {
        var html = Composer(baseUrl: "", seoBaseUrl: "https://flowos.example")
            .Compose("booking.confirmed", "Subject", "Body");

        Assert.NotNull(html);
        Assert.Contains("https://flowos.example/brand/wordmark-light@2x.png", html, StringComparison.Ordinal);
    }

    // A whitespace-only value is the same defect wearing different clothes, and it is what a hand-edited
    // .env produces.
    [Fact]
    public void WhitespaceOnlyBaseUrls_ComposeNoLetter() =>
        Assert.Null(Composer(baseUrl: "   ", seoBaseUrl: "  ").Compose("booking.confirmed", "Subject", "Body"));

    // The caller's own origin wins over configuration, and exists where configuration does not. This is how
    // the two auth mails keep their HTML half on a deployment that configures neither key: they hold an
    // origin already, resolved from the request.
    [Fact]
    public void CallerSuppliedOrigin_BuildsTheLetterEvenWithNoConfigurationAtAll()
    {
        var html = Composer(baseUrl: null).Compose(
            EmailLetterMoodMap.PasswordResetKey, "Subject", "Body",
            absoluteLink: "https://from-the-request.test/account/reset-password?token=x",
            origin: "https://from-the-request.test");

        Assert.NotNull(html);
        Assert.Contains("https://from-the-request.test/brand/wordmark-light@2x.png", html, StringComparison.Ordinal);
    }

    // ── The production-markup rules the mockup deliberately does not follow ─────────────────────────────

    [Theory]
    [InlineData("booking.confirmed")]
    [InlineData("booking.host_notified")]
    [InlineData("telegram.waitlist.promoted")]
    [InlineData("privacy.export_requested")]
    [InlineData("privacy.export_rejected")]
    [InlineData(EmailLetterMoodMap.PasswordResetKey)]
    public void Markup_UsesNoCustomPropertiesAndNoModernLayout(string templateKey)
    {
        var html = Compose(templateKey);

        // Outlook resolves var() to NOTHING and renders the element unstyled — a white-on-white letter, not
        // a degraded one. This is the single most consequential markup rule in the spec.
        Assert.DoesNotContain("var(", html, StringComparison.Ordinal);

        // Outlook 2016–2021 renders through Word, which supports neither.
        Assert.DoesNotContain("display:flex", html, StringComparison.Ordinal);
        Assert.DoesNotContain("display:grid", html, StringComparison.Ordinal);

        // Inline SVG is one of the most reliably broken things in email (Gmail, Outlook desktop, Yahoo).
        Assert.DoesNotContain("<svg", html, StringComparison.Ordinal);
    }

    // The lead's own body IS the table — "A visitor left their contact on /bring-flowos:" then five
    // "Label: {value}" lines — so a fact block prints those five pairs a second time in the same letter.
    // The spec called this "the only five-row block" from the parameter list, without reading the body the
    // parameters go into; #4124 corrected both.
    //
    // The realistic body is passed here on purpose: every other test of this key uses a synthetic one, and
    // a synthetic body is exactly why the duplication was invisible.
    [Fact]
    public void FactBlock_ConversionLead_RendersNone_BecauseItsBodyIsAlreadyTheTable()
    {
        var html = Compose(
            "platform.conversion_lead_captured", Facts(),
            body: "A visitor left their contact on /bring-flowos:\n\nName: Yaroslav\nEmail: ya@example.com\n"
                + "City: Lviv\nDiscipline: Aikido\nSubmitted: 2026-08-17 09:41");

        Assert.DoesNotContain("<th scope=\"row\"", html, StringComparison.Ordinal);

        // Counted with the PREHEADER removed. That block is the first ~90 characters of the prose by
        // design, so it repeats these values legitimately and invisibly — counting the whole document
        // scored 2 and looked exactly like the duplication this test exists to catch.
        var visible = WithoutPreheader(html);
        Assert.Equal(1, CountOf(visible, "ya@example.com"));
        Assert.Equal(1, CountOf(visible, "Yaroslav"));
    }

    [Fact]
    public void Markup_LayoutTablesArePresentational_AndTheFactTableIsNot()
    {
        var html = Compose("booking.host_notified", new Dictionary<string, string>
        {
            ["Name"] = "Olena",
            ["ClassName"] = "Yoga",
        });

        // Every layout table is announced as presentation so a screen reader does not read the letter as a
        // grid. The fact block is the one REAL table and keeps its semantics, labels included.
        Assert.Equal(
            CountOf(html, "<table"),
            CountOf(html, "role=\"presentation\"") + 1);
        Assert.Contains("<th scope=\"row\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Markup_CarriesTheDarkMediaBlockAndTheColorSchemeDeclarations()
    {
        var html = Compose("booking.confirmed");

        Assert.Contains("@media (prefers-color-scheme: dark)", html, StringComparison.Ordinal);
        Assert.Contains("name=\"color-scheme\" content=\"light dark\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"supported-color-schemes\" content=\"light dark\"", html, StringComparison.Ordinal);

        // The light palette must be the INLINE default, because the <style> element is the part clients
        // strip. Exactly one <style>, and the letter's plane tone written inline beside it.
        Assert.Equal(1, CountOf(html, "<style>"));
        Assert.Contains($"background:{EmailLetterPalette.PaperLight}", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Markup_WordmarkIsTwoRasterImagesWithExplicitGeometryAndAlt()
    {
        var html = Compose("booking.confirmed");

        // `currentColor` cannot travel into a PNG, so the theme swap is two assets toggled by the dark
        // block. Explicit width/height because Outlook needs them; a real alt because the letter must be
        // comprehensible with images disabled.
        Assert.Contains($"src=\"{BaseUrl}/brand/wordmark-light@2x.png\" width=\"140\" height=\"50\" alt=\"FlowOS\"", html, StringComparison.Ordinal);
        Assert.Contains($"src=\"{BaseUrl}/brand/wordmark-dark@2x.png\" width=\"140\" height=\"50\" alt=\"FlowOS\"", html, StringComparison.Ordinal);
    }

    // ── The CTA: conditional on a destination that half the keys do not have ───────────────────────────

    // The whole of #4139, seen from the letter. The key-only overload still answers null for this key, so a
    // renderer that asked `Resolve(key)` would drop the button on exactly the three letters #4139 fixed —
    // and they would look identical to the ones that never had a destination.
    [Fact]
    public void CallToAction_BookingHostKey_UsesTheRouteStoredOnTheNotification()
    {
        var html = Compose("booking.host_notified", new Dictionary<string, string>
        {
            ["Name"] = "Olena",
            ["ClassName"] = "Yoga",
            [NotificationParameterKeys.TargetRoute] = "/practitioner/schedule",
        });

        Assert.Contains($"href=\"{BaseUrl}/practitioner/schedule\"", html, StringComparison.Ordinal);
    }

    // The same key, from a row written before #4139: no stored target, and nothing can recover one. The
    // block is OMITTED — not rendered disabled, and not pointed at the front door, which would cost the
    // reader a click to discover the letter could not tell them where to go.
    [Fact]
    public void CallToAction_BookingHostKeyWithNoStoredRoute_RendersNoButtonAtAll()
    {
        var html = Compose("booking.host_notified", new Dictionary<string, string>
        {
            ["Name"] = "Olena",
            ["ClassName"] = "Yoga",
        });

        Assert.DoesNotContain("bgcolor=", html, StringComparison.Ordinal);
        Assert.DoesNotContain(BaseUrl + "/me/feed", html, StringComparison.Ordinal);
    }

    // ЗВЕРШЕНО forbids the CTA BY RULE, not by plumbing — and this key is the proof, because
    // NotificationTarget.Resolve DOES answer /me/feed for it. A letter that reports a finished thing and
    // then offers a button teaches the reader that every letter has one.
    [Fact]
    public void CallToAction_SettledMood_RendersNoButtonEvenThoughTheRouteResolves()
    {
        Assert.NotNull(FlowOS.Web.Notifications.NotificationTarget.Resolve("booking.confirmed"));

        Assert.DoesNotContain("bgcolor=", Compose("booking.confirmed"), StringComparison.Ordinal);
    }

    // #7626 (D42-E5) — the new sign-in letter carries «Це не я», to the screen where the other devices are signed out.
    [Fact]
    public void CallToAction_NewSignIn_IsThisWasNotMe_ToSecurity()
    {
        var html = Compose("account.new_sign_in", parameters: new Dictionary<string, string> { ["TargetRoute"] = "/settings?active=security" });

        Assert.Contains("This wasn", html, StringComparison.Ordinal);
        Assert.Contains(BaseUrl + "/settings?active=security", html, StringComparison.Ordinal);
    }

    // ВІДМОВА likewise: there is no self-service remedy for a declined privacy request, and a button would
    // imply one. Its next step is a human, which the postscript carries.
    [Fact]
    public void CallToAction_RefusalMood_RendersNoButtonAndCarriesTheReplyPostscript()
    {
        var html = Compose("privacy.export_rejected", replyToAddress: TestEmailLetterComposer.ReplyToAddress);

        Assert.DoesNotContain("bgcolor=", html, StringComparison.Ordinal);
        Assert.Contains("Reply to this message", html, StringComparison.Ordinal);
    }

    // #4142 — the sentence and the header are ONE fact read once (EmailLetterReplyTo), so the copy asking
    // for a reply appears exactly where the message will carry a Reply-To. Both directions, because the
    // failure this closes is the letter that asks a refused person to answer `no-reply@`: an assertion on
    // the configured case alone passes with the condition inverted.
    [Theory]
    [InlineData("en", null, "A person will be in touch")]
    [InlineData("en", TestEmailLetterComposer.ReplyToAddress, "Reply to this message and a person will help you.")]
    // The postscript goes through `WebUtility.HtmlEncode` like every other string in the letter. The
    // Ukrainian apostrophe is the typographic ’ (U+2019, design-policy → Ukrainian Copy Style, #5892),
    // which HtmlEncode leaves as is. The ASCII ' it replaced came out as &#39;, so an expectation copied
    // from the resx would pass or fail depending on which apostrophe the copy happens to use.
    [InlineData("uk", null, "З вами зв’яжеться людина")]
    [InlineData("uk", TestEmailLetterComposer.ReplyToAddress, "Дайте відповідь на цей лист")]
    public void RefusalPostscript_AsksForAReplyOnlyWhereOneIsDeliverable(
        string culture, string? replyToAddress, string expected)
    {
        var html = WithCulture(culture, () => Compose("privacy.deletion_rejected", replyToAddress: replyToAddress));

        Assert.Contains(expected, html, StringComparison.Ordinal);
    }

    // The affordance is the ВІДМОВА mood's alone. A Reply-To on every letter would make a mailbox staffed
    // for refusals the destination for the whole catalogue — and the configured address being present is
    // exactly the state in which that regression would be invisible.
    [Theory]
    [InlineData("booking.confirmed")]
    [InlineData("privacy.export_requested")]
    [InlineData("booking.host_notified")]
    public void ReplyTo_IsNotOfferedOnAnyOtherMood(string templateKey)
    {
        Assert.Null(EmailLetterReplyTo.For(
            templateKey, new EmailOptions { ReplyToAddress = TestEmailLetterComposer.ReplyToAddress }));

        Assert.Equal(
            TestEmailLetterComposer.ReplyToAddress,
            EmailLetterReplyTo.For(
                "privacy.export_rejected",
                new EmailOptions { ReplyToAddress = TestEmailLetterComposer.ReplyToAddress }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ReplyTo_UnsetMeansNoHeaderAtAll_NeverAFabricatedOne(string? configured)
    {
        Assert.Null(EmailLetterReplyTo.For("privacy.export_rejected", new EmailOptions { ReplyToAddress = configured }));
    }

    // A configured value that is not an address degrades to NO header and the fallback copy — it must not
    // reach the sender, which treats a malformed Reply-To as permanent and would have the dispatch worker
    // mark the notification `WillRetry: false`. One typo would then mean a refused person never receives
    // the letter at all, and correcting the config afterwards does not bring the dropped rows back.
    //
    // `a@b.c, d@e.f` is the one that went red in CI while green here: `MailAddress.TryCreate` rejects it on
    // this dev host and ACCEPTS it on the build node. The rule is now ours — a list is refused explicitly —
    // so this case asserts our decision rather than the host runtime's tolerance.
    [Theory]
    [InlineData("support")]
    [InlineData("a@b.c, d@e.f")]
    [InlineData("a@b.c; d@e.f")]
    [InlineData("@flowos.ua")]
    public void ReplyTo_ConfiguredButNotAnAddress_DegradesRatherThanLosingTheLetter(string configured)
    {
        var options = new EmailOptions { ReplyToAddress = configured };

        Assert.Null(EmailLetterReplyTo.For("privacy.export_rejected", options));
        Assert.True(EmailLetterReplyTo.IsMisconfigured(options));

        var html = Compose("privacy.export_rejected", replyToAddress: configured);
        Assert.Contains("A person will be in touch", html, StringComparison.Ordinal);
    }

    // The control: a well-formed address is NOT reported as misconfigured, and neither is an unset one.
    [Theory]
    [InlineData(null)]
    [InlineData(TestEmailLetterComposer.ReplyToAddress)]
    public void ReplyTo_WellFormedOrUnset_IsNotReportedAsMisconfigured(string? configured)
    {
        Assert.False(EmailLetterReplyTo.IsMisconfigured(new EmailOptions { ReplyToAddress = configured }));
    }

    // ── The worker's wiring, which nothing else in the build can see ───────────────────────────────────

    // #4142 — the message the dispatch worker hands the sender. Without this, dropping the reply-to at the
    // call site leaves every other test green while the letter asks for a reply it cannot receive.
    [Theory]
    [InlineData("privacy.export_rejected", TestEmailLetterComposer.ReplyToAddress)]
    [InlineData("privacy.deletion_rejected", TestEmailLetterComposer.ReplyToAddress)]
    [InlineData("booking.confirmed", null)]
    [InlineData("privacy.export_requested", null)]
    public void DispatchWorker_CarriesTheReplyToOnRefusalsAndOnNothingElse(string templateKey, string? expected)
    {
        var message = EmailNotificationDispatchWorker.BuildMessage(
            templateKey, "student@example.com", "A subject line", "Body.", "<p>Body.</p>",
            new EmailOptions { ReplyToAddress = TestEmailLetterComposer.ReplyToAddress });

        Assert.Equal(expected, message.ReplyTo);

        // The rest of the envelope is unchanged by #4142 — a positional record gains a parameter quietly.
        Assert.Equal("student@example.com", message.To);
        Assert.Equal("A subject line", message.Subject);
        Assert.Equal("Body.", message.Body);
        Assert.Equal("<p>Body.</p>", message.HtmlBody);
    }

    // ── The one fill in the design system ──────────────────────────────────────────────────────────────

    // DoD item 6, and deliberately not "spot-checked by eye": the fill is asserted to be --take-dark and
    // NOT bare --take, whose 3.7:1 behind --ink-on-take is the reason --take-dark exists (#3393).
    [Fact]
    public void CallToAction_UsesTakeDarkNotTake_AndClearsAaInBothThemes()
    {
        var html = Compose(EmailLetterMoodMap.PasswordResetKey, absoluteLink: BaseUrl + "/account/reset-password?token=x");

        Assert.Contains($"bgcolor=\"{EmailLetterPalette.TakeDarkLight}\"", html, StringComparison.Ordinal);
        Assert.Contains($"color:{EmailLetterPalette.InkOnTakeLightTheme}", html, StringComparison.Ordinal);
        Assert.Contains($".fl-cta a {{ color:{EmailLetterPalette.InkOnTake} !important; }}", html, StringComparison.Ordinal);

        // Bare --take's own two values, read out of radzen-theme.css rather than recalled: #5e7a3f light,
        // #88a55f dark. Named literally so that "simplifying" the fill back to --take fails here rather
        // than in someone's inbox. (The first draft of this line asserted #7d9d55, which is not a FlowOS
        // token at all — an assertion that could never fail, and would have read as protection.)
        Assert.DoesNotContain("#5e7a3f", html, StringComparison.Ordinal);
        Assert.DoesNotContain("#88a55f", html, StringComparison.Ordinal);

        Assert.True(Contrast(EmailLetterPalette.TakeDarkLight, EmailLetterPalette.InkOnTakeLightTheme) >= 4.5);
        Assert.True(Contrast(EmailLetterPalette.TakeDarkDark, EmailLetterPalette.InkOnTake) >= 4.5);
    }

    // DoD item 6's real form. The letter writes literal hex because Outlook cannot resolve var(), which
    // means it holds a COPY of the token layer — and a copy silently goes stale. This reads the values back
    // out of radzen-theme.css, the source of truth `design-tokens.md` itself defers to, so a retune of any
    // of these tokens fails here instead of shipping a letter in last quarter's colour.
    //
    // --rose-ink is the row that proves the direction matters: `design-tokens.md` still documents #a3452e /
    // #cf7d68, which the CSS's own comment records as the measurements that FAILED AA and forced the
    // retune (#4131). Taking the doc at face value would have shipped a rejected value in both themes.
    [Theory]
    [InlineData("--paper-deep", EmailLetterPalette.PaperDeepLight, EmailLetterPalette.PaperDeepDark)]
    [InlineData("--paper", EmailLetterPalette.PaperLight, EmailLetterPalette.PaperDark)]
    [InlineData("--paper-1", EmailLetterPalette.Paper1Light, EmailLetterPalette.Paper1Dark)]
    [InlineData("--sumi", EmailLetterPalette.SumiLight, EmailLetterPalette.SumiDark)]
    [InlineData("--sumi-2", EmailLetterPalette.Sumi2Light, EmailLetterPalette.Sumi2Dark)]
    [InlineData("--sumi-3", EmailLetterPalette.Sumi3Light, EmailLetterPalette.Sumi3Dark)]
    [InlineData("--take-ink", EmailLetterPalette.TakeInkLight, EmailLetterPalette.TakeInkDark)]
    [InlineData("--wave-ink", EmailLetterPalette.WaveInkLight, EmailLetterPalette.WaveInkDark)]
    [InlineData("--ouchre-ink", EmailLetterPalette.OuchreInkLight, EmailLetterPalette.OuchreInkDark)]
    [InlineData("--rose-ink", EmailLetterPalette.RoseInkLight, EmailLetterPalette.RoseInkDark)]
    // --take-dark is `var(--take-hi)` in the CSS, so the letter's copy is compared against what it
    // dereferences to. Reading `--take-dark` itself would compare a hex against the string "var(--take-hi)".
    [InlineData("--take-hi", EmailLetterPalette.TakeDarkLight, EmailLetterPalette.TakeDarkDark)]
    [InlineData("--ink-on-take", EmailLetterPalette.InkOnTake, EmailLetterPalette.InkOnTake)]
    public void Palette_MatchesTheLiveThemeTokens(string token, string light, string dark)
    {
        var declared = DeclaredValues(token);

        // Two declarations and no more: one per theme, in source order. A token that stopped being
        // theme-split (or grew a third declaration) is a change this comparison cannot interpret, and
        // failing is the honest answer.
        Assert.Equal(2, declared.Count);
        Assert.Equal(light, declared[0]);
        Assert.Equal(dark, declared[1]);
    }

    // The control for the theory above: the reader must be able to answer "no". A token that is not in the
    // file at all has to come back empty rather than matching something.
    [Fact]
    public void Palette_TokenReader_FindsNothingForATokenThatDoesNotExist() =>
        Assert.Empty(DeclaredValues("--not-a-flowos-token"));

    private static IReadOnlyList<string> DeclaredValues(string token)
    {
        var css = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css"));

        return
        [
            .. System.Text.RegularExpressions.Regex
                .Matches(css, $@"^\s*{System.Text.RegularExpressions.Regex.Escape(token)}:\s*([^;]+);",
                    System.Text.RegularExpressions.RegexOptions.Multiline)
                .Select(match => match.Groups[1].Value.Trim()),
        ];
    }

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("test.repo_root_not_found");
    }

    // The rungs the letter actually sets text on, both themes. --sumi-4 is excluded from the palette by
    // name (1.78:1, clears nothing); this is what proves the ones that remain do clear.
    [Theory]
    [InlineData(EmailLetterPalette.SumiLight, EmailLetterPalette.PaperLight)]
    [InlineData(EmailLetterPalette.Sumi2Light, EmailLetterPalette.PaperLight)]
    [InlineData(EmailLetterPalette.Sumi3Light, EmailLetterPalette.Paper1Light)]
    [InlineData(EmailLetterPalette.SumiDark, EmailLetterPalette.PaperDark)]
    [InlineData(EmailLetterPalette.Sumi2Dark, EmailLetterPalette.PaperDark)]
    [InlineData(EmailLetterPalette.Sumi3Dark, EmailLetterPalette.Paper1Dark)]
    public void TextInk_ClearsAa(string ink, string ground) =>
        Assert.True(Contrast(ink, ground) >= 4.5, $"{ink} on {ground} is {Contrast(ink, ground):F2}:1");

    // ── The fact block ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void FactBlock_NumericValueIsTabular_AndTheTextValueIsNot()
    {
        var html = Compose("payment.host_received", new Dictionary<string, string>
        {
            ["Price"] = "450,00 ₴",
            ["Name"] = "Olena Kravchuk",
        });

        var priceRow = RowContaining(html, "450,00");
        var nameRow = RowContaining(html, "Olena Kravchuk");

        Assert.Contains("font-variant-numeric:tabular-nums", priceRow, StringComparison.Ordinal);
        Assert.DoesNotContain("font-variant-numeric", nameRow, StringComparison.Ordinal);
    }

    // ЧЕРГА suppresses the block by rule even though this key HAS the parameters — the unresolved credit
    // lives in the order, and a copy in the letter goes stale the moment the queue moves.
    [Fact]
    public void FactBlock_QueueMood_RendersNoBlockThoughTheParametersExist()
    {
        var html = Compose("payment.host_over_settled", new Dictionary<string, string>
        {
            ["Price"] = "450,00 ₴",
            ["Name"] = "Olena Kravchuk",
        });

        Assert.DoesNotContain("450,00", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<th scope=\"row\"", html, StringComparison.Ordinal);
    }

    // A row whose parameter is absent says less rather than saying "{Name}" — the same direction the
    // template resolver takes when a required parameter is missing.
    [Fact]
    public void FactBlock_OmitsRowsWhoseParameterIsMissing()
    {
        var html = Compose("booking.host_notified", new Dictionary<string, string> { ["Name"] = "Olena" });

        Assert.Contains("Olena", html, StringComparison.Ordinal);
        Assert.Equal(1, CountOf(html, "<th scope=\"row\""));
        Assert.DoesNotContain("{", RowContaining(html, "Olena"), StringComparison.Ordinal);
    }

    // #4143 — the ВІКНО mood's one exception (spec § The fact block / § The accent ink touches exactly two
    // things): the deadline VALUE takes the mood's accent ink, not --sumi like every other fact value.
    [Fact]
    public void FactBlock_WaitlistPromoted_DeadlineValue_TakesTheAccentInk()
    {
        var html = Compose("telegram.waitlist.promoted", new Dictionary<string, string>
        {
            ["DeadlineAt"] = "19 August, 14:35",
        });

        var deadlineRow = RowContaining(html, "19 August, 14:35");

        Assert.Contains($"color:{EmailLetterPalette.OuchreInkLight}", deadlineRow, StringComparison.Ordinal);
        Assert.DoesNotContain($"color:{EmailLetterPalette.SumiLight}", deadlineRow, StringComparison.Ordinal);
        Assert.DoesNotContain("font-variant-numeric", deadlineRow, StringComparison.Ordinal);
    }

    // The other two ВІКНО keys produce no parameter at all, so the block stays omitted rather than
    // rendered empty — the same rule #4124 shipped, still true after #4143 gave the third key a row.
    [Theory]
    [InlineData("attendance.class.closed")]
    [InlineData("collaboration.invited")]
    public void FactBlock_WindowMood_OtherTwoKeys_StillRenderNoBlock(string templateKey)
    {
        var html = Compose(templateKey);

        Assert.DoesNotContain("<th scope=\"row\"", html, StringComparison.Ordinal);
    }

    // ── КЛЮЧ: the link becomes the button and stops being a raw URL ────────────────────────────────────

    [Theory]
    [InlineData("en")]
    [InlineData("uk")]
    public void KeyMood_MovesTheLinkIntoTheButtonAndTheLastParagraphIntoThePostscript(string culture)
    {
        var link = BaseUrl + "/account/reset-password?email=a%40b.c&token=xyz";
        var body = culture == "uk"
            ? "Хтось попросив відновити пароль до цього облікового запису FlowOS.\n\n" +
              $"Відкрийте посилання, щоб задати новий:\n{link}\n\n" +
              "Якщо це були не ви, просто проігноруйте цей лист — пароль залишиться попереднім."
            : "Someone asked to reset the password for this FlowOS account.\n\n" +
              $"Open this link to choose a new one:\n{link}\n\n" +
              "If it wasn't you, you can ignore this message — your password stays as it is.";

        var html = WithCulture(culture, () => Compose(
            EmailLetterMoodMap.PasswordResetKey, body: body, absoluteLink: link, ctaText: "Set a new password"));

        // The URL survives exactly once — as the button's href. The plain-text alternative still carries it
        // inline, which is what a client rendering no HTML needs.
        Assert.Equal(1, CountOf(html, link.Replace("&", "&amp;", StringComparison.Ordinal)));
        Assert.Contains(">Set a new password<", html, StringComparison.Ordinal);

        // The lead-in sentence stays in the prose; only the URL's own line left it.
        var leadIn = culture == "uk" ? "Відкрийте посилання" : "Open this link";
        Assert.Contains(leadIn, html, StringComparison.Ordinal);

        var security = culture == "uk" ? "просто проігноруйте цей лист" : "you can ignore this message";
        Assert.Contains(security, html, StringComparison.Ordinal);
        Assert.Contains("font-size:13px", ParagraphContaining(html, security), StringComparison.Ordinal);

        // The letter's own CHROME is localized too, and this is the half a component test usually misses:
        // the suite resolves the neutral (English) catalogue unless the culture is set, so a shell that
        // never looked at the uk resx at all would pass every assertion above — they are about the body,
        // which is passed in. `lang` matters for the same reason: a screen reader pronouncing Ukrainian
        // prose as English is the failure mode.
        Assert.Contains($"<html lang=\"{culture}\">", html, StringComparison.Ordinal);
        Assert.Contains(culture == "uk" ? ">Доступ<" : ">Key<", html, StringComparison.Ordinal);
        Assert.Contains(
            culture == "uk" ? "Транзакційні листи не можна вимкнути." : "Transactional mail cannot be turned off.",
            html, StringComparison.Ordinal);
    }

    // The dispatch workers run outside a request, so their culture is the host process's. On a machine
    // defaulting to one we ship no catalogue for, every string resolves from the neutral English resx — and
    // declaring that machine's language on the document would have a screen reader pronounce English prose
    // as Russian. Only a culture we actually publish can be claimed.
    [Theory]
    [InlineData("uk", "uk")]
    [InlineData("en", "en")]
    [InlineData("ru", "en")]
    [InlineData("de", "en")]
    public void Language_DeclaresOnlyACultureWeActuallyShip(string threadCulture, string expected)
    {
        var html = WithCulture(threadCulture, () => Compose("booking.confirmed"));

        Assert.Contains($"<html lang=\"{expected}\">", html, StringComparison.Ordinal);
    }

    // The inbox preview comes from the CLEANED prose, not the raw body. Computed before КЛЮЧ strips the
    // raw-URL line, a 90-character window over Email.ConfirmEmail.Body — whose first line is 88 characters
    // — ended "… recover your account: h…", the preview trailing off into the reset URL.
    [Fact]
    public void Preheader_NeverBleedsIntoTheStrippedLink()
    {
        var link = BaseUrl + "/account/confirm-email?userId=abc&token=verylongtokenvalue";
        var html = Compose(
            EmailLetterMoodMap.ConfirmEmailKey,
            body: $"Welcome to FlowOS! Confirm this email address so it can be used to recover your account:\n{link}"
                + "\n\nIf you didn't create this account, you can ignore this message.",
            absoluteLink: link);

        var preheader = Enclosing(html, "Welcome to FlowOS", "<div", "</div>");

        Assert.DoesNotContain("/account/confirm-email", preheader, StringComparison.Ordinal);
        Assert.DoesNotContain("verylongtoken", preheader, StringComparison.Ordinal);
    }

    [Fact]
    public void KeyMood_HasNoFactBlock_EverKey()
    {
        // No fact block, ever: there is nothing to tabulate, and a table next to a credential link is a
        // phishing silhouette. Parameters are supplied here precisely so the rule is what suppresses it.
        var html = Compose(
            EmailLetterMoodMap.PasswordResetKey,
            new Dictionary<string, string> { ["Name"] = "Olena" },
            absoluteLink: BaseUrl + "/x");

        Assert.DoesNotContain("<th scope=\"row\"", html, StringComparison.Ordinal);
    }

    // ── The footer's opt-out ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Footer_OperationalMail_LinksToThePreferenceMatrix()
    {
        var html = Compose("collaboration.invited");

        Assert.Contains($"{BaseUrl}/settings?active=notifications", html, StringComparison.Ordinal);
    }

    // Transactional mail is non-opt-outable, so the letter must not fabricate an unsubscribe link.
    [Fact]
    public void Footer_TransactionalMail_CarriesNoOptOut()
    {
        Assert.Equal(
            NotificationCategory.Transactional,
            NotificationTaxonomy.Classify("privacy.export_requested").Category);

        Assert.DoesNotContain("active=notifications", Compose("privacy.export_requested"), StringComparison.Ordinal);
    }

    // The two auth mails are UNREGISTERED, and the taxonomy's default for an unregistered key is
    // Operational. Taking that default here would have offered to unsubscribe someone from password
    // resets — which is why the footer asks `IsRegistered` first and the delivery path does not.
    //
    // BOTH halves, in one test on purpose. The first draft suppressed the link and left the sentence
    // saying a notification setting had caused the letter — a footer that sends the reader looking for a
    // switch that does not exist, which is worse than one that does neither. Caught by rendering the
    // letter, not by any assertion that existed at the time.
    [Fact]
    public void Footer_PasswordReset_ClaimsNoPreference_InEitherHalf()
    {
        Assert.False(NotificationTaxonomy.IsRegistered(EmailLetterMoodMap.PasswordResetKey));

        var html = Compose(EmailLetterMoodMap.PasswordResetKey, absoluteLink: BaseUrl + "/x");

        Assert.DoesNotContain("active=notifications", html, StringComparison.Ordinal);
        Assert.DoesNotContain("notification setting", html, StringComparison.Ordinal);
        Assert.Contains("Transactional mail cannot be turned off", html, StringComparison.Ordinal);
    }

    // The control for the pair above: the same two sentences, the other way round, on a key that IS
    // governed by a preference. Without it both assertions pass against a footer that never says either.
    [Fact]
    public void Footer_OperationalMail_ClaimsThePreference_InBothHalves()
    {
        var html = Compose("collaboration.invited");

        Assert.Contains("notification setting", html, StringComparison.Ordinal);
        Assert.DoesNotContain("cannot be turned off", html, StringComparison.Ordinal);
    }

    // ── The eyebrow ────────────────────────────────────────────────────────────────────────────────────

    // Mood is carried by a WORD as well as an ink, never by colour alone — which matters more here than in
    // the app, because a forced-inversion client changes the ink and cannot change the word.
    [Theory]
    [InlineData("booking.confirmed", "Settled", EmailLetterPalette.TakeInkLight)]
    [InlineData("booking.host_notified", "Movement", EmailLetterPalette.WaveInkLight)]
    [InlineData("telegram.waitlist.promoted", "Window", EmailLetterPalette.OuchreInkLight)]
    [InlineData("privacy.export_requested", "Queue", EmailLetterPalette.OuchreInkLight)]
    [InlineData("privacy.export_rejected", "Refusal", EmailLetterPalette.RoseInkLight)]
    public void Eyebrow_CarriesTheMoodsWordAndItsAccentInk(string templateKey, string word, string ink)
    {
        var html = Compose(templateKey);

        Assert.Contains($">{word}<", html, StringComparison.Ordinal);
        Assert.Contains($"letter-spacing:.14em;text-transform:uppercase;color:{ink}", html, StringComparison.Ordinal);
    }

    // The accent touches the rule and the eyebrow and NOTHING else — not the headline, not the prose, not
    // the fact values, not the footer. A mood expressed by tinting the body text would trade the reader's
    // ability to read the letter for the writer's ability to signal a category.
    [Fact]
    public void AccentInk_TouchesExactlyTwoElements()
    {
        var html = Compose("privacy.export_rejected");

        Assert.Equal(2, CountOf(html, EmailLetterPalette.RoseInkLight));
    }

    // ── The digest is a container, not a seventh mood ──────────────────────────────────────────────────

    [Fact]
    public void Digest_StacksEntriesWithTheirOwnEyebrows_AndCarriesNoPerEntryButton()
    {
        var html = Composer().ComposeDigest("Your FlowOS digest", "You have 2 update(s):",
        [
            new EmailLetterDigestItem("booking.confirmed", "Booking confirmed", "Your spot is held."),
            new EmailLetterDigestItem("collaboration.invited", "You were invited", "A studio invited you."),
        ]);

        Assert.NotNull(html);
        Assert.Contains("You have 2 update(s):", html, StringComparison.Ordinal);
        Assert.Contains(">Settled<", html, StringComparison.Ordinal);
        Assert.Contains(">Window<", html, StringComparison.Ordinal);

        // N buttons in one letter is N primary actions, which §3 forbids for the reason it always does —
        // and `collaboration.invited` resolves to a real route, so this is a rule and not an absence.
        Assert.DoesNotContain("bgcolor=", html, StringComparison.Ordinal);

        // One letter, one wordmark.
        Assert.Equal(1, CountOf(html, "wordmark-light@2x.png"));
    }

    // The digest is the one letter whose title and headline differ — subject «Your FlowOS digest», headline
    // «You have N update(s):». The parameter was accepted and silently dropped at first, and the tab read
    // the headline; an ordinary letter passes the same string twice, which is what made it easy to miss.
    [Fact]
    public void Digest_TitleIsTheSubject_NotTheHeadline()
    {
        var html = Composer().ComposeDigest("Your FlowOS digest", "You have 2 update(s):",
        [
            new EmailLetterDigestItem("booking.confirmed", "Booking confirmed", "Your spot is held."),
            new EmailLetterDigestItem("collaboration.invited", "You were invited", "A studio invited you."),
        ]);

        Assert.NotNull(html);
        Assert.Contains("<title>Your FlowOS digest</title>", html, StringComparison.Ordinal);
    }

    // All-or-nothing: the rows are all marked sent on ONE outcome, so a digest that quietly dropped the
    // unmapped entry would tell the reader about one of two updates and record both as delivered.
    [Fact]
    public void Digest_WithAnUnmappedItem_ComposesNoLetter() =>
        Assert.Null(Composer().ComposeDigest("Digest", "You have 2 update(s):",
        [
            new EmailLetterDigestItem("booking.confirmed", "Booking confirmed", "Your spot is held."),
            new EmailLetterDigestItem("something.unregistered", "Who knows", "Anything at all."),
        ]));

    // ── The six moods, and the previews an operator needs to finish the job ────────────────────────────

    /// <summary>
    /// Renders one letter per mood and, when <c>FLOWOS_EMAIL_LETTER_PREVIEW_DIR</c> is set, writes them out.
    /// </summary>
    /// <remarks>
    /// The last DoD item of #4124 is "each of the six moods verified rendering in a real client (Gmail web /
    /// Apple Mail / Outlook desktop), light and dark". **No test can do that, and no screenshot can either**
    /// — a browser render tells you what Blink does with the markup, and the three load-bearing claims this
    /// design rests on are all about what Blink is NOT: that Outlook renders `var()` unstyled, that inline
    /// SVG is dead in Gmail/Outlook/Yahoo, that `bgcolor` survives the Word engine. All three are READ, not
    /// observed. So this test does the half a machine can do — every mood renders, with the blocks its rule
    /// says it carries — and hands the operator six files for the half it cannot.
    /// </remarks>
    [Fact]
    public void EveryMood_Renders_AndWritesAPreviewWhenAsked()
    {
        var previewDirectory = Environment.GetEnvironmentVariable("FLOWOS_EMAIL_LETTER_PREVIEW_DIR");
        if (previewDirectory is not null)
            Directory.CreateDirectory(previewDirectory);

        foreach (var (mood, templateKey, parameters, link) in Specimens())
        {
            var html = Compose(
                templateKey, parameters,
                body: "First paragraph of the letter.\n\nSecond paragraph, which is where the detail lives.",
                absoluteLink: link,
                ctaText: link is null ? null : "Do the thing");

            Assert.Contains($"fl-rule-{EmailLetterPalette.AccentClass(mood)}", html, StringComparison.Ordinal);

            if (previewDirectory is not null)
                File.WriteAllText(Path.Combine(previewDirectory, $"{mood}.html"), html);
        }
    }

    private static IEnumerable<(EmailLetterMood Mood, string Key, Dictionary<string, string>? Parameters, string? Link)> Specimens()
    {
        yield return (EmailLetterMood.Key, EmailLetterMoodMap.PasswordResetKey, null, BaseUrl + "/account/reset-password?token=x");
        yield return (EmailLetterMood.Settled, "payment.host_received",
            new Dictionary<string, string> { ["Price"] = "450,00 ₴", ["Name"] = "Olena Kravchuk" }, null);
        yield return (EmailLetterMood.Movement, "booking.host_notified",
            new Dictionary<string, string>
            {
                ["Name"] = "Olena Kravchuk",
                ["ClassName"] = "Morning practice",
                [NotificationParameterKeys.TargetRoute] = "/practitioner/schedule",
            }, null);
        yield return (EmailLetterMood.Window, "telegram.waitlist.promoted",
            new Dictionary<string, string> { ["DeadlineAt"] = "19 August, 14:35" }, null);
        yield return (EmailLetterMood.Queue, "privacy.export_requested", null, null);
        yield return (EmailLetterMood.Refusal, "privacy.export_rejected", null, null);
    }

    // ── Escaping ───────────────────────────────────────────────────────────────────────────────────────

    // Subject and body are resolved copy, but the fact values are notification PARAMETERS — a client's own
    // name, typed by them. This is the only place attacker-controlled text reaches the markup.
    [Fact]
    public void ParameterValues_AreHtmlEscaped()
    {
        var html = Compose("booking.host_notified", new Dictionary<string, string>
        {
            ["Name"] = "<script>alert(1)</script>",
            ["ClassName"] = "Yoga",
        });

        Assert.DoesNotContain("<script>", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", html, StringComparison.Ordinal);
    }

    // ── Fixtures ───────────────────────────────────────────────────────────────────────────────────────

    private static string Compose(
        string templateKey,
        IReadOnlyDictionary<string, string>? parameters = null,
        string body = "First paragraph.\n\nSecond paragraph.",
        string? absoluteLink = null,
        string? ctaText = null,
        string? replyToAddress = null)
    {
        var html = Composer(replyToAddress: replyToAddress)
            .Compose(templateKey, "A subject line", body, parameters, absoluteLink, ctaText);
        Assert.NotNull(html);
        return html;
    }

    private static Dictionary<string, string> Facts() => new()
    {
        ["Name"] = "Yaroslav",
        ["Email"] = "ya@example.com",
        ["City"] = "Lviv",
        ["Discipline"] = "Aikido",
        ["SubmittedAt"] = "2026-08-17 09:41",
    };

    private static EmailLetterComposer Composer(
        string? baseUrl = BaseUrl, string? seoBaseUrl = null, string? replyToAddress = null) =>
        TestEmailLetterComposer.Create(baseUrl, seoBaseUrl, replyToAddress);

    private static T WithCulture<T>(string culture, Func<T> action)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            return action();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>The letter minus its hidden preheader, which repeats the prose's opening by design.</summary>
    private static string WithoutPreheader(string html)
    {
        var start = html.IndexOf("<div style=\"display:none;", StringComparison.Ordinal);
        Assert.True(start >= 0, "The letter has no preheader — that is itself a defect.");

        var end = html.IndexOf("</div>", start, StringComparison.Ordinal) + "</div>".Length;
        return html.Remove(start, end - start);
    }

    private static int CountOf(string haystack, string needle)
    {
        var count = 0;
        var index = haystack.IndexOf(needle, StringComparison.Ordinal);
        while (index >= 0)
        {
            count++;
            index = haystack.IndexOf(needle, index + needle.Length, StringComparison.Ordinal);
        }

        return count;
    }

    private static string RowContaining(string html, string value) => Enclosing(html, value, "<tr", "</tr>");

    private static string ParagraphContaining(string html, string value) => Enclosing(html, value, "<p ", "</p>");

    private static string Enclosing(string html, string value, string open, string close)
    {
        var at = html.IndexOf(value, StringComparison.Ordinal);
        Assert.True(at >= 0, $"'{value}' is not in the letter at all.");

        var start = html.LastIndexOf(open, at, StringComparison.Ordinal);
        var end = html.IndexOf(close, at, StringComparison.Ordinal);
        return html[start..(end + close.Length)];
    }

    /// WCAG 2.x relative-luminance contrast ratio, so the token pairs are MEASURED rather than eyeballed.
    private static double Contrast(string first, string second)
    {
        var a = Luminance(first);
        var b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(string hex)
    {
        var value = hex.TrimStart('#');
        var channels = new[] { value[..2], value[2..4], value[4..6] }
            .Select(pair => int.Parse(pair, NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0)
            .Select(c => c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4))
            .ToArray();

        return (0.2126 * channels[0]) + (0.7152 * channels[1]) + (0.0722 * channels[2]);
    }
}
