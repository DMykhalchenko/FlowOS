// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Email;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Notifications;
using FlowOS.Web.Notifications.Letter;
using FlowOS.Web.Pricing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7625 / DEC-337 — the letter's shell: a table of details, the operator's requisites in the footer, a Subject that names the matter, and a From name that
// is the space's. Everything here is a string that leaves the process, so the shape is held by assertions on the markup and on the message built around it.
public sealed class EmailLetterShellTests
{
    private const string BaseUrl = TestEmailLetterComposer.BaseUrl;

    private static readonly PricingMerchantOptions Merchant = new()
    {
        LegalName = "ФОП Мархальчук Д. С.",
        RegistrationId = "3456789012",
        Address = "вул. Сагайдачного, 12, Київ",
    };

    private static Dictionary<string, string> Details() => new()
    {
        ["ClassName"] = "Вечірня віньяса",
        ["When"] = "вт, 14 жовтня · 19:00",
        ["Where"] = "Світлий зал · вул. Сагайдачного, 12",
    };

    // ── The table of details ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Details_BookingConfirmed_AreATableOfThreeRows_WhatWhenWhere()
    {
        var html = Compose("booking.confirmed", Details());

        Assert.Equal(3, CountOf(html, "<th scope=\"row\""));
        Assert.Contains("Вечірня віньяса", RowContaining(html, "Вечірня віньяса"), StringComparison.Ordinal);
        Assert.Contains(Encoded("вт, 14 жовтня · 19:00"), RowContaining(html, "вт, 14 жовтня"), StringComparison.Ordinal);
        Assert.Contains("Світлий зал", RowContaining(html, "Світлий зал"), StringComparison.Ordinal);

        // In the order of the board — what, when, where.
        Assert.True(html.IndexOf("Вечірня віньяса", StringComparison.Ordinal) < html.IndexOf("вт, 14 жовтня", StringComparison.Ordinal));
        Assert.True(html.IndexOf("вт, 14 жовтня", StringComparison.Ordinal) < html.IndexOf("Світлий зал", StringComparison.Ordinal));
    }

    [Fact]
    public void Details_LabelsAreLocalised_InUkrainian()
    {
        var html = WithCulture("uk", () => Compose("booking.confirmed", Details()));

        Assert.Contains(">Заняття<", html, StringComparison.Ordinal);
        Assert.Contains(">Коли<", html, StringComparison.Ordinal);
        Assert.Contains(">Де<", html, StringComparison.Ordinal);
    }

    // A place that did not resolve is a row left out, not a row that says nothing — the same direction the template resolver takes.
    [Fact]
    public void Details_WithoutAPlace_LeaveTheWhereRowOut()
    {
        var parameters = Details();
        parameters.Remove("Where");

        var html = Compose("booking.confirmed", parameters);

        Assert.Equal(2, CountOf(html, "<th scope=\"row\""));
    }

    // The sum is a Numeric row — the money column that aligns down the table.
    [Fact]
    public void Details_TheSum_IsATabularRow()
    {
        var html = Compose("payment.host_received", new Dictionary<string, string> { ["Price"] = "300,00 ₴", ["Name"] = "Олена" });

        Assert.Contains("font-variant-numeric:tabular-nums", RowContaining(html, "300,00"), StringComparison.Ordinal);
    }

    // The ЗВЕРШЕНО mood permits a table but never a button: the control for the three-row assertion above, which would also pass for a letter that
    // grew a CTA along with its table.
    [Fact]
    public void Details_DoNotGiveASettledLetterAButton()
    {
        var html = Compose("booking.confirmed", Details());

        Assert.DoesNotContain("bgcolor=", html, StringComparison.Ordinal);
    }

    // ── The footer ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Footer_CarriesTheRequisitesAndTheAddress_FromTheMerchantOptions()
    {
        var html = WithCulture("uk", () => Compose("booking.confirmed", Details(), merchant: Merchant));

        var footer = html[html.LastIndexOf("ФОП Мархальчук", StringComparison.Ordinal)..];

        Assert.Contains(Encoded("ФОП Мархальчук Д. С. · ЄДРПОУ 3456789012"), footer, StringComparison.Ordinal);
        Assert.Contains("вул. Сагайдачного, 12, Київ", footer, StringComparison.Ordinal);
        Assert.Contains($"href=\"{BaseUrl}/privacy\"", footer, StringComparison.Ordinal);
        Assert.Contains(">Політика приватності<", footer, StringComparison.Ordinal);
    }

    // The footer's order is the reason, then the operator, then the policy — and the requisites sit AFTER the reason, never in front of it.
    [Fact]
    public void Footer_SaysWhyFirst_ThenWhoIsBehindIt()
    {
        var html = Compose("booking.confirmed", Details(), merchant: Merchant);

        var reason = html.IndexOf("Transactional mail cannot be turned off", StringComparison.Ordinal);
        var operatorLine = html.IndexOf("ФОП Мархальчук", StringComparison.Ordinal);
        var policy = html.IndexOf("/privacy", StringComparison.Ordinal);

        Assert.True(reason >= 0 && reason < operatorLine && operatorLine < policy);
    }

    // The values are an operator's own configuration, but they are still markup: escaped like every other string in the letter.
    [Fact]
    public void Footer_EscapesTheRequisites()
    {
        var html = Compose(
            "booking.confirmed", Details(), merchant: new PricingMerchantOptions { LegalName = "A & <b>B</b>" });

        Assert.Contains("A &amp; &lt;b&gt;B&lt;/b&gt;", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>B</b>", html, StringComparison.Ordinal);
    }

    // An unconfigured deployment prints NO requisite — never a placeholder, never an empty line. The policy link still ships, because it needs no
    // configuration. The control for the test above: it would also pass for a footer that printed the requisites unconditionally.
    [Fact]
    public void Footer_WithNoMerchantConfigured_OmitsTheRequisites_ButKeepsThePolicy()
    {
        var html = Compose("booking.confirmed", Details());

        Assert.DoesNotContain("Reg. no.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<br><a href=\"" + BaseUrl + "/privacy\"", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"{BaseUrl}/privacy\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Footer_WithOnlyAnAddress_PrintsOnlyTheAddress()
    {
        var html = Compose("booking.confirmed", Details(), merchant: new PricingMerchantOptions { Address = "Київ, вул. Хрещатик, 1" });

        Assert.Contains("Київ, вул. Хрещатик, 1<br>", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" · Reg. no.", html, StringComparison.Ordinal);
    }

    // Every letter has the footer — a password reset and a digest included, because the requisites are the operator's, not the mood's.
    [Fact]
    public void Footer_IsOnTheAuthLetterAndTheDigest_Too()
    {
        var reset = Compose(EmailLetterMoodMap.PasswordResetKey, absoluteLink: BaseUrl + "/x", merchant: Merchant);
        var digest = TestEmailLetterComposer.Create(merchant: Merchant).ComposeDigest(
            "Your FlowOS digest", "You have 1 update(s):", [new EmailLetterDigestItem("booking.confirmed", "Booking confirmed", "Held.")]);

        Assert.NotNull(digest);
        Assert.Contains("вул. Сагайдачного, 12, Київ", reset, StringComparison.Ordinal);
        Assert.Contains("вул. Сагайдачного, 12, Київ", digest, StringComparison.Ordinal);
        Assert.Contains($"href=\"{BaseUrl}/privacy\"", digest, StringComparison.Ordinal);
    }

    // The footer's links ride the dark override that already exists (`.fl-sumi-3 a`) — the policy link has to be inside a `fl-sumi-3` element.
    [Fact]
    public void Footer_PolicyLink_IsInsideTheDarkAwareFooterInk()
    {
        var html = Compose("booking.confirmed", Details());

        var paragraph = ParagraphContaining(html, "/privacy");

        Assert.Contains("class=\"fl-sumi-3\"", paragraph, StringComparison.Ordinal);
    }

    // ── The Subject: the heading and the subject of the matter ─────────────────────────────────────────

    [Fact]
    public void Subject_IsTheHeading_ThenTheClass_ThenItsTime()
    {
        var subject = EmailLetterSubject.Of(
            "Оплату отримано", new Dictionary<string, string> { ["ClassName"] = "Вечірня віньяса", ["When"] = "вт 19:00" });

        Assert.Equal("Оплату отримано · Вечірня віньяса, вт 19:00", subject);
    }

    [Fact]
    public void Subject_WithoutATime_IsTheHeadingAndTheClass()
    {
        Assert.Equal(
            "Місце для вас · Mat Pilates",
            EmailLetterSubject.Of("Місце для вас", new Dictionary<string, string> { ["ClassName"] = "Mat Pilates" }));
    }

    [Fact]
    public void Subject_WithNoClass_IsTheHeadingAlone()
    {
        Assert.Equal("Heading", EmailLetterSubject.Of("Heading", null));
        Assert.Equal("Heading", EmailLetterSubject.Of("Heading", new Dictionary<string, string> { ["When"] = "вт 19:00" }));
        Assert.Equal("Heading", EmailLetterSubject.Of("Heading", new Dictionary<string, string> { ["ClassName"] = "  " }));
    }

    // booking.terms_changed substitutes `{ClassName}` into its own subject; the class is not said twice.
    [Fact]
    public void Subject_ThatAlreadyNamesTheClass_IsLeftAlone()
    {
        Assert.Equal(
            "Зміни в занятті «Йога»",
            EmailLetterSubject.Of("Зміни в занятті «Йога»", new Dictionary<string, string> { ["ClassName"] = "Йога", ["When"] = "вт 19:00" }));
    }

    // A class name is typed by a person and MailMessage.Subject refuses a line break: a refused subject is a letter that never arrives.
    [Fact]
    public void Subject_FlattensLineBreaks_SoTheHeaderIsAcceptable()
    {
        var subject = EmailLetterSubject.Of("Heading", new Dictionary<string, string> { ["ClassName"] = "Yoga\r\nBcc: x@evil.test" });

        Assert.DoesNotContain('\r', subject);
        Assert.DoesNotContain('\n', subject);
        Assert.Equal("Heading · Yoga Bcc: x@evil.test", subject);
        Assert.NotNull(new System.Net.Mail.MailMessage { Subject = subject }.Subject);
    }

    // The worker: the letter's headline is the heading alone, the message's Subject is heading + matter — both from one Render.
    [Fact]
    public void Render_SendsTheMatterInTheSubject_AndTheHeadingAsTheHeadline()
    {
        var templates = Substitute.For<IEmailTemplateResolver>();
        templates.Resolve(Arg.Any<string>(), Arg.Any<IReadOnlyDictionary<string, string>?>()).Returns(("Оплату отримано", "Дякуємо."));
        var letters = new CapturingComposer();

        var (subject, _, _) = EmailNotificationDispatchWorker.Render(
            Request("booking.confirmed", tenant: null, Details()), templates, letters);

        Assert.Equal("Оплату отримано · Вечірня віньяса, вт, 14 жовтня · 19:00", subject);
        Assert.Equal("Оплату отримано", letters.Subject);
    }

    // ── The sender ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Sender_ALetterOfASpacesMatter_ComesFromTheSpacesName_OnThePlatformAddress()
    {
        var space = TenantId.New();

        var (message, options) = await SendAsync(Request("booking.confirmed", space), TenantNamed(space, "Простір Дихання"));

        Assert.Equal("Простір Дихання через FlowOS", message.FromName);

        // The name changes; the address does not, and nothing makes the letter answerable.
        Assert.Equal("no-reply@flowos.ua", options.FromAddress);
        Assert.Null(options.ReplyToAddress);
        Assert.Null(message.ReplyTo);
    }

    // The control: the same tenant, a key of the PLATFORM's own matter (a subscription, money owed to FlowOS), keeps the platform's name.
    [Theory]
    [InlineData("subscription.suspended")]
    [InlineData("privacy.export_ready")]
    [InlineData("collaboration.invited")]
    public async Task Sender_APlatformLetter_KeepsThePlatformsName_EvenWhenItCarriesATenant(string templateKey)
    {
        var space = TenantId.New();

        var (message, _) = await SendAsync(Request(templateKey, space), TenantNamed(space, "Простір Дихання"));

        Assert.Null(message.FromName);
    }

    [Fact]
    public async Task Sender_ASpaceThatNoLongerResolves_FallsBackToThePlatformsName()
    {
        var space = TenantId.New();
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns((Tenant?)null);

        var (message, _) = await SendAsync(Request("booking.confirmed", space), tenants);

        Assert.Null(message.FromName);
    }

    // A name is typed by a person and goes into a header: control and bidirectional characters are removed, and a name that is nothing but them
    // falls back instead of producing «  через FlowOS».
    [Fact]
    public async Task Sender_TheSpacesName_IsCleanedLikeAnyTypedSenderName()
    {
        var space = TenantId.New();

        var (message, _) = await SendAsync(Request("booking.confirmed", space), TenantNamed(space, "Простір\r\n‮Дихання"));
        Assert.Equal("ПростірДихання через FlowOS", message.FromName);
    }

    [Fact]
    public async Task Sender_ATeachersMarker_WinsOverTheSpace()
    {
        var space = TenantId.New();
        var request = Request("booking.confirmed", space, StudioLessSender.Parameters("Олена Марчук"));

        var (message, _) = await SendAsync(request, TenantNamed(space, "Простір Дихання"));

        Assert.Equal("Олена Марчук через FlowOS", message.FromName);
    }

    [Fact]
    public async Task Sender_ARequestWithNoSpace_NeverAsksForOne()
    {
        var tenants = Substitute.For<ITenantRepository>();

        var (message, _) = await SendAsync(Request("booking.confirmed", tenant: null), tenants);

        Assert.Null(message.FromName);
        await tenants.DidNotReceiveWithAnyArgs().FindAsync(default, default);
    }

    [Fact]
    public void Sender_FromNameIsTheNameThenThroughFlowOS_InTheRenderCulture() =>
        Assert.Equal("Простір через FlowOS", StudioLessSender.Through("Простір"));

    // ── ReplyToAddress stays unset ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void ReplyTo_IsUnsetByDefault_AndTheAddressIsTheNoReplyOne()
    {
        var options = new EmailOptions();

        Assert.Null(options.ReplyToAddress);
        Assert.Equal("no-reply@flowos.ua", options.FromAddress);
    }

    // Unset means no header on ANY letter, the refusal included — not a header carrying a fabricated mailbox.
    [Theory]
    [InlineData("booking.confirmed")]
    [InlineData("privacy.export_rejected")]
    public void ReplyTo_NoLetterCarriesOne_WhenUnset(string templateKey) =>
        Assert.Null(EmailNotificationDispatchWorker.BuildMessage(
            templateKey, "a@b.c", "Subject", "Body", null, new EmailOptions()).ReplyTo);

    // ── Fixtures ───────────────────────────────────────────────────────────────────────────────────────

    private sealed class CapturingComposer : IEmailLetterComposer
    {
        public string? Subject { get; private set; }

        public string? Compose(
            string templateKey, string subject, string body,
            IReadOnlyDictionary<string, string>? parameters = null,
            string? absoluteLink = null, string? callToActionText = null, string? origin = null)
        {
            Subject = subject;
            return null;
        }

        public string? ComposeDigest(string subject, string header, IReadOnlyList<EmailLetterDigestItem> items) => null;
    }

    private sealed class OkSender : IEmailSender
    {
        public EmailMessage? Last { get; private set; }

        public bool IsConfigured => true;

        public Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Last = message;
            return Task.FromResult(true);
        }
    }

    private static NotificationRequest Request(string templateKey, TenantId? tenant, Dictionary<string, string>? extra = null)
    {
        var parameters = new Dictionary<string, string> { [NotificationParameterKeys.RecipientAddress] = "person@example.com" };
        foreach (var (key, value) in extra ?? [])
            parameters[key] = value;

        return NotificationRequest.Create(
            tenant, NotificationChannel.Email, templateKey, $"actor:{Guid.NewGuid()}", $"corr-{Guid.NewGuid():N}",
            channelConfigured: true, duplicateRequest: false, parameters: parameters);
    }

    private static ITenantRepository TenantNamed(TenantId id, string name)
    {
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(id, Arg.Any<CancellationToken>()).Returns(Tenant.Create(id, name, "prostir"));
        return tenants;
    }

    private static async Task<(EmailMessage Message, EmailOptions Options)> SendAsync(
        NotificationRequest notification, ITenantRepository tenants)
    {
        var repository = Substitute.For<INotificationRepository>();
        repository.FindAsync(notification.Id, Arg.Any<TenantId?>(), Arg.Any<CancellationToken>()).Returns(notification);
        repository.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var templates = Substitute.For<IEmailTemplateResolver>();
        templates.Resolve(Arg.Any<string>(), Arg.Any<IReadOnlyDictionary<string, string>?>()).Returns(("Subject", "Body"));

        var options = new EmailOptions();
        var services = new ServiceCollection()
            .AddSingleton(new MarkNotificationSentHandler(repository))
            .AddSingleton(new MarkNotificationFailedHandler(repository))
            .AddSingleton(new MarkNotificationUndeliverableHandler(repository))
            .AddSingleton(templates)
            .AddSingleton<IEmailLetterComposer>(new CapturingComposer())
            .AddSingleton(Options.Create(options))
            .AddSingleton(tenants)
            .BuildServiceProvider();

        var sender = new OkSender();
        var delivered = await EmailNotificationDispatchWorker.ProcessOneAsync(
            notification, services, sender, NullLogger.Instance, CancellationToken.None);

        Assert.True(delivered);
        return (sender.Last!, options);
    }

    private static string Compose(
        string templateKey,
        IReadOnlyDictionary<string, string>? parameters = null,
        string? absoluteLink = null,
        PricingMerchantOptions? merchant = null)
    {
        var html = TestEmailLetterComposer.Create(merchant: merchant)
            .Compose(templateKey, "A subject line", "First paragraph.\n\nSecond paragraph.", parameters, absoluteLink);
        Assert.NotNull(html);
        return html;
    }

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

    // The markup is HTML-encoded (a middle dot is `&#183;`); the reader sees the character, the test compares what is on the wire.
    private static string Encoded(string value) => System.Net.WebUtility.HtmlEncode(value);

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
        var at = html.LastIndexOf(value, StringComparison.Ordinal);
        Assert.True(at >= 0, $"'{value}' is not in the letter at all.");

        var start = html.LastIndexOf(open, at, StringComparison.Ordinal);
        var end = html.IndexOf(close, at, StringComparison.Ordinal);
        return html[start..(end + close.Length)];
    }
}
