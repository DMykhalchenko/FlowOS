using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

// #3644. A notification is REQUESTED once with a channel-agnostic key and delivered on whichever channel
// can reach the person; this resolver's own dictionary is keyed `telegram.*`. The booking confirmation was
// requested as `booking.confirmed`, missed here, and died after three retries — a client booked a class and
// heard nothing back.
public sealed class TelegramMessageTemplateResolverTests
{
    private readonly ITelegramMessageTemplateResolver _resolver =
        new TelegramMessageTemplateResolver(NullLogger<TelegramMessageTemplateResolver>.Instance);

    [Fact]
    public void TheKeyTheBookingHandlerActuallyRequests_Resolves()
        => Assert.NotNull(_resolver.Resolve("booking.confirmed", "uk"));

    // The other spelling must keep working: `telegram.waitlist.promoted` is the name this notification is
    // registered under in NotificationTaxonomy, and its handler requests it that way.
    [Fact]
    public void TheAlreadyPrefixedKey_StillResolves()
        => Assert.NotNull(_resolver.Resolve(TelegramTemplateKeys.WaitlistPromoted, "uk"));

    // The control. Without it, "the key resolves" would also pass for a resolver that returns a template
    // for anything — and the sender's "no template registered" warning would be a shape nothing produces.
    // D52-P8 — the reminder had NO Telegram text until now (the control above: the confirmation key resolves, so this absence was real, not a lookup that never ran).
    [Fact]
    public void TheReminderKey_Resolves_UnderBothSpellings()
    {
        Assert.NotNull(_resolver.Resolve("booking.reminder.upcoming", "uk"));
        Assert.Equal(_resolver.Resolve("booking.reminder.upcoming", "uk"), _resolver.Resolve(TelegramTemplateKeys.BookingReminderUpcoming, "uk"));
    }

    // DEC-339 item 3 (#7628) — the suspension notice is requested as `platform.tenant.suspended` and found by the one `telegram.` prefix step, in both languages, with no placeholder left in the text.
    // The control is a key that does not exist: it resolves to null, so the absence is a real answer of this resolver (#12704 gave the subscription keys texts, so one of them is no longer a control).
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void TheSuspensionNotice_Resolves_ForTheOwner(string locale)
    {
        var text = _resolver.Resolve("platform.tenant.suspended", locale);

        Assert.NotNull(text);
        Assert.DoesNotContain("{", text);
        Assert.Equal(text, _resolver.Resolve(TelegramTemplateKeys.TenantSuspended, locale));
        Assert.Null(_resolver.Resolve("platform.tenant.no_such_notice", locale));
    }

    // #12704 — every notice of a subscription's life that SubscriptionSubjectNotificationHandler requests on Telegram has a text in both languages;
    // without one the dispatcher marks the request Failed and retries it. The control is a key that does not exist, which resolves to null.
    // DEC-338 (#7627) — the question of the second step of a cancel, the answer that keeps the booking, and the three button labels.
    [Theory]
    [InlineData(TelegramTemplateKeys.BookingCancelConfirm)]
    [InlineData(TelegramTemplateKeys.BookingCancelKept)]
    [InlineData(TelegramTemplateKeys.ButtonCancelBooking)]
    [InlineData(TelegramTemplateKeys.ButtonYesCancel)]
    [InlineData(TelegramTemplateKeys.ButtonNo)]
    [InlineData(TelegramTemplateKeys.ButtonTakeSeat)]
    [InlineData(TelegramTemplateKeys.ButtonRoute)]
    [InlineData(TelegramTemplateKeys.WaitlistSeatTaken)]
    [InlineData(TelegramTemplateKeys.WaitlistOfferGone)]
    public void TheCancelStepTexts_Resolve_InBothLanguages(string key)
    {
        var resolver = new TelegramMessageTemplateResolver(NullLogger<TelegramMessageTemplateResolver>.Instance);

        var uk = resolver.Resolve(key, "uk");
        var en = resolver.Resolve(key, "en");

        Assert.False(string.IsNullOrWhiteSpace(uk));
        Assert.False(string.IsNullOrWhiteSpace(en));
        Assert.NotEqual(uk, en);
    }

    [Theory]
    [InlineData("charge_failed")]
    [InlineData("suspended")]
    [InlineData("trial_expired")]
    [InlineData("card_missing")]
    [InlineData("ended_without_card")]
    [InlineData("discount_expired")]
    [InlineData("trial_extended")]
    [InlineData("grace_granted")]
    [InlineData("charge_retry_requested")]
    [InlineData("dunning_stopped")]
    [InlineData("dunning_restarted")]
    [InlineData("cancellation_scheduled")]
    [InlineData("invoice_settlement_confirmed")]
    [InlineData("suspension_lifted")]
    public void ASubscriptionNotice_Resolves_InBothLanguages(string notice)
    {
        var key = "platform.subscription." + notice;

        var uk = _resolver.Resolve(key, "uk");
        var en = _resolver.Resolve(key, "en");

        Assert.False(string.IsNullOrWhiteSpace(uk));
        Assert.False(string.IsNullOrWhiteSpace(en));
        Assert.NotEqual(uk, en);
        Assert.DoesNotContain("{", uk);
        Assert.DoesNotContain("{", en);
        Assert.Null(_resolver.Resolve("platform.subscription.no_such_notice", "uk"));
    }

    // «Де» — hall · address · its clarification — reaches the message of the confirmation and of the reminder; without it the static text is sent, never a raw {Where}.
    [Theory]
    [InlineData("booking.confirmed")]
    [InlineData("booking.reminder.upcoming")]
    public void WhereLine_IsPartOfTheMessage_WhenCarried_AndTheStaticTextIsSentWhenNot(string key)
    {
        var with = _resolver.Resolve(key, "uk", new Dictionary<string, string>
        {
            ["ClassName"] = "Вечірня віньяса",
            ["When"] = "13 листопада, 18:00",
            ["Where"] = "Зал 1 · вул. Сагайдачного, 12, Київ · 2 поверх",
        });
        Assert.Contains("Де: Зал 1 · вул. Сагайдачного, 12, Київ · 2 поверх", with);
        Assert.DoesNotContain("{", with);

        var without = _resolver.Resolve(key, "uk", new Dictionary<string, string> { ["ClassName"] = "Вечірня віньяса", ["When"] = "13 листопада, 18:00" });
        Assert.DoesNotContain("Де:", without);
        Assert.DoesNotContain("{", without);
    }

    [Fact]
    public void AnUnknownKey_StillResolvesToNothing()
        => Assert.Null(_resolver.Resolve("booking.invented", "uk"));

    // One prefix, once. `telegram.telegram.booking.confirmed` is not a key anyone should be able to reach.
    [Fact]
    public void ThePrefixIsNotAppliedTwice()
        => Assert.Null(_resolver.Resolve("telegram.booking.invented", "uk"));

    // Locale fallback is unchanged by the lookup change: a bare key must land on the same template the
    // prefixed one does, in the same language.
    [Fact]
    public void BothSpellingsOfTheSameKey_ResolveToTheSameText()
        => Assert.Equal(
            _resolver.Resolve(TelegramTemplateKeys.BookingConfirmed, "uk"),
            _resolver.Resolve("booking.confirmed", "uk"));

    // #3890 — a "host" leg with every required parameter substitutes them into the message.
    [Fact]
    public void Resolve_ParametersPresent_SubstitutesPlaceholders()
    {
        var text = _resolver.Resolve(
            TelegramTemplateKeys.BookingHostNotified, "en",
            new Dictionary<string, string> { ["Name"] = "Olena", ["ClassName"] = "Yoga" });

        Assert.Equal("New booking for Yoga from Olena.", text);
    }

    // A required parameter missing must degrade to the old static text — never leak a raw {Token}.
    [Fact]
    public void Resolve_MissingRequiredParameter_DegradesToStaticText_WithNoRawPlaceholder()
    {
        var text = _resolver.Resolve(
            TelegramTemplateKeys.BookingHostNotified, "en",
            new Dictionary<string, string> { ["Name"] = "Olena" });

        Assert.Equal("New booking for your class.", text);
        Assert.DoesNotContain('{', text!);
    }

    // No parameters at all is the same as missing every one of them.
    [Fact]
    public void Resolve_NoParametersSupplied_DegradesToStaticText()
        => Assert.Equal(
            "New booking for your class.",
            _resolver.Resolve(TelegramTemplateKeys.BookingHostNotified, "en"));

    // A key that carries no declared placeholders is unaffected by a Parameters bag being passed at all.
    [Fact]
    public void Resolve_UnparameterizedKey_IgnoresSuppliedParameters()
        => Assert.Equal(
            _resolver.Resolve("booking.confirmed", "uk"),
            _resolver.Resolve("booking.confirmed", "uk", new Dictionary<string, string> { ["Name"] = "Olena" }));

    // #6336 — the checkout link rides the booking reply itself, in both policy shapes and both languages.
    [Theory]
    [InlineData(TelegramTemplateKeys.BookingPaymentRequired, "uk")]
    [InlineData(TelegramTemplateKeys.BookingPaymentRequired, "en")]
    [InlineData(TelegramTemplateKeys.BookingPaymentOffered, "uk")]
    [InlineData(TelegramTemplateKeys.BookingPaymentOffered, "en")]
    public void Resolve_PaymentReply_CarriesTheCheckoutLink(string key, string locale)
    {
        const string url = "https://pay.example/checkout?x=1";

        var text = _resolver.Resolve(key, locale, new Dictionary<string, string> { ["PayUrl"] = url });

        Assert.Contains(url, text);
        Assert.DoesNotContain('{', text!);
    }

    // #6336 — without the link the reply degrades to text that is still true, never a raw {PayUrl}.
    [Theory]
    [InlineData(TelegramTemplateKeys.BookingPaymentRequired)]
    [InlineData(TelegramTemplateKeys.BookingPaymentOffered)]
    public void Resolve_PaymentReply_WithoutTheLink_DegradesWithNoRawPlaceholder(string key)
    {
        var text = _resolver.Resolve(key, "uk");

        Assert.NotNull(text);
        Assert.DoesNotContain('{', text);
    }
}
