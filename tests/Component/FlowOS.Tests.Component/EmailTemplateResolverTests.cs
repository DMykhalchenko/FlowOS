using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #3890 — one of the four "host" legs, exercised end to end through the resolver's actual lookup shape
// (Email.<key>.Subject / .Body / .Body.Templated).
public sealed class EmailTemplateResolverTests
{
    [Fact]
    public void Resolve_ParametersPresent_SubstitutesPlaceholdersInSubjectAndBody()
    {
        var resolver = new EmailTemplateResolver(new FakeLocalizer(), NullLogger<EmailTemplateResolver>.Instance);

        var (subject, body) = resolver.Resolve(
            "booking.host_notified",
            new Dictionary<string, string> { ["Name"] = "Olena", ["ClassName"] = "Yoga" });

        Assert.Equal("New booking for your class", subject);
        Assert.Equal("Olena just booked a spot in Yoga. See the details in FlowOS.", body);
    }

    // D52-P8 (owner 09.11 22:09): «Де» is NOT required by the reminder — it has a second templated variant, used only when the request carries it.
    [Fact]
    public void Resolve_ReminderWithWhere_UsesTheVariantThatSaysWhere()
    {
        var resolver = new EmailTemplateResolver(new FakeLocalizer(), NullLogger<EmailTemplateResolver>.Instance);

        var (_, body) = resolver.Resolve(
            "booking.reminder.upcoming",
            new Dictionary<string, string> { ["ClassName"] = "Yoga", ["When"] = "13 Nov, 18:00", ["Where"] = "Hall 1 · 12 Main St, Kyiv · 2nd floor" });

        Assert.Equal("Yoga starts 13 Nov, 18:00. Where: Hall 1 · 12 Main St, Kyiv · 2nd floor. See you there.", body);
    }

    // The control: without «Де» the reminder reads exactly as before — a class whose place did not resolve is still reminded of, never degraded to the static text.
    [Fact]
    public void Resolve_ReminderWithoutWhere_StaysTheTemplatedBodyItWasBefore()
    {
        var resolver = new EmailTemplateResolver(new FakeLocalizer(), NullLogger<EmailTemplateResolver>.Instance);

        var (_, body) = resolver.Resolve(
            "booking.reminder.upcoming", new Dictionary<string, string> { ["ClassName"] = "Yoga", ["When"] = "13 Nov, 18:00" });

        Assert.Equal("Yoga starts 13 Nov, 18:00. See you there.", body);
        Assert.DoesNotContain('{', body);
    }

    // #11704 (owner 29.11) — «Нагадати» is pressed by a studio and by the teacher who is the payee of a class in a rented hall, so the letter names neither: the real resources, both languages, with and without the sum.
    [Theory]
    [InlineData("uk", "Нагадуємо про оплату 300 ₴ за заняття, яке ви забронювали. Завершіть оплату у FlowOS.", "Нагадуємо про оплату заняття, яке ви забронювали. Завершіть оплату у FlowOS.")]
    [InlineData("en", "A reminder about the payment of 300 ₴ for a class you booked. Complete the payment in FlowOS.", "A reminder about the payment for a class you booked. Complete the payment in FlowOS.")]
    public void ThePaymentReminder_NamesNoSpace(string culture, string withSum, string withoutSum)
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance);
        var resolver = new EmailTemplateResolver(new StringLocalizer<SharedResource>(factory), NullLogger<EmailTemplateResolver>.Instance);
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo(culture);

            Assert.Equal(withSum, resolver.Resolve("payment.client_payment_reminder", new Dictionary<string, string> { ["Price"] = "300 ₴" }).Body);
            Assert.Equal(withoutSum, resolver.Resolve("payment.client_payment_reminder").Body);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }

    // flowos-ops#3376 — a pushed key with no text failed every tick on production. Each key of the push catalogue either has its own words here or is worded by its handler.
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void EveryPushedKey_HasItsWords(string culture)
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance);
        var resolver = new EmailTemplateResolver(new StringLocalizer<SharedResource>(factory), NullLogger<EmailTemplateResolver>.Instance);
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo(culture);

            // The space's search for a teacher is a row of «Потребує дії» only: its key is the switch a person holds it by, and nothing requests a push of it.
            var unworded = FlowOS.Modules.Notifications.Domain.Taxonomy.PushEventCatalog.PushedKeys
                .Where(key => key != FlowOS.Modules.Notifications.Domain.Taxonomy.PushSettingsCatalog.SpaceSeekKey)
                .Where(key => Record.Exception(() => resolver.Resolve(key)) is not null)
                .ToList();

            Assert.Empty(unworded);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }

    // A required parameter missing must degrade to the static Body — never leak a raw {Token}.
    [Fact]
    public void Resolve_MissingRequiredParameter_DegradesToStaticBody_WithNoRawPlaceholder()
    {
        var resolver = new EmailTemplateResolver(new FakeLocalizer(), NullLogger<EmailTemplateResolver>.Instance);

        var (_, body) = resolver.Resolve(
            "booking.host_notified", new Dictionary<string, string> { ["Name"] = "Olena" });

        Assert.Equal("Someone just booked a spot in one of your classes. See the details in FlowOS.", body);
        Assert.DoesNotContain('{', body);
    }

    [Fact]
    public void Resolve_NoParametersSupplied_DegradesToStaticBody()
    {
        var resolver = new EmailTemplateResolver(new FakeLocalizer(), NullLogger<EmailTemplateResolver>.Instance);

        var (_, body) = resolver.Resolve("booking.host_notified");

        Assert.Equal("Someone just booked a spot in one of your classes. See the details in FlowOS.", body);
    }

    [Fact]
    public void Resolve_UnparameterizedKey_IgnoresSuppliedParameters()
    {
        var resolver = new EmailTemplateResolver(new FakeLocalizer(), NullLogger<EmailTemplateResolver>.Instance);

        var withoutParams = resolver.Resolve("booking.confirmed");
        var withParams = resolver.Resolve("booking.confirmed", new Dictionary<string, string> { ["Name"] = "Olena" });

        Assert.Equal(withoutParams, withParams);
    }

    [Fact]
    public void Resolve_UnknownKey_ThrowsRatherThanSendAnEmptyEmail()
    {
        var resolver = new EmailTemplateResolver(new FakeLocalizer(), NullLogger<EmailTemplateResolver>.Instance);

        Assert.Throws<InvalidOperationException>(() => resolver.Resolve("booking.invented"));
    }

    // #5502 — the requester's email used to never reach this template at all (the alerter passed
    // `parameters: null`), so the body could only ever render "Someone asked...". Exercised the same way
    // as the booking trio above: present substitutes, absent degrades to the static, name-free Body.
    [Fact]
    public void Resolve_PrivacyExportRequested_ParametersPresent_SubstitutesRequesterName()
    {
        var resolver = new EmailTemplateResolver(new FakeLocalizer(), NullLogger<EmailTemplateResolver>.Instance);

        var (_, body) = resolver.Resolve(
            "privacy.export_requested", new Dictionary<string, string> { ["Name"] = "olena@example.com" });

        Assert.Equal("olena@example.com asked FlowOS for a copy of their data.", body);
    }

    [Fact]
    public void Resolve_PrivacyExportRequested_NoParameters_DegradesToStaticBody()
    {
        var resolver = new EmailTemplateResolver(new FakeLocalizer(), NullLogger<EmailTemplateResolver>.Instance);

        var (_, body) = resolver.Resolve("privacy.export_requested");

        Assert.Equal("Someone asked FlowOS for a copy of their data.", body);
        Assert.DoesNotContain('{', body);
    }

    // Mirrors the SharedResource resx shape closely enough to exercise the resolver's real lookup keys
    // without pulling in the full localization host.
    private sealed class FakeLocalizer : IStringLocalizer<SharedResource>
    {
        private static readonly Dictionary<string, string> Strings = new()
        {
            ["Email.booking.host_notified.Subject"] = "New booking for your class",
            ["Email.booking.host_notified.Body"] = "Someone just booked a spot in one of your classes. See the details in FlowOS.",
            ["Email.booking.host_notified.Body.Templated"] = "{Name} just booked a spot in {ClassName}. See the details in FlowOS.",
            ["Email.booking.confirmed.Subject"] = "Your booking is confirmed",
            ["Email.booking.confirmed.Body"] = "Your place is confirmed. See the details in FlowOS.",
            ["Email.booking.reminder.upcoming.Subject"] = "Your class is soon",
            ["Email.booking.reminder.upcoming.Body"] = "You have a class coming up. See the details in FlowOS.",
            ["Email.booking.reminder.upcoming.Body.Templated"] = "{ClassName} starts {When}. See you there.",
            ["Email.booking.reminder.upcoming.Body.TemplatedWhere"] = "{ClassName} starts {When}. Where: {Where}. See you there.",
            ["Email.privacy.export_requested.Subject"] = "A data export request is waiting",
            ["Email.privacy.export_requested.Body"] = "Someone asked FlowOS for a copy of their data.",
            ["Email.privacy.export_requested.Body.Templated"] = "{Name} asked FlowOS for a copy of their data.",
        };

        public LocalizedString this[string name] =>
            Strings.TryGetValue(name, out var value) ? new(name, value) : new(name, name, resourceNotFound: true);

        public LocalizedString this[string name, params object[] arguments] => this[name];

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
