using System.Globalization;
using FlowOS.Web.Booking;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Tests.Component;

// #11443 — the code → text maps of the booking forms (VenuelessBookingPage, BookingPage's guest form, BookingWidgetPage) were `switch` expressions
// of rows (complexity 77, 85 and 84 on the coverage report's Risk Hotspots); they are tables now, and a table is tested row by row. The rows below
// are what those switches answered, written out here independently of the tables, so a row dropped or pointed at another key turns this red;
// every key a table names must exist in the neutral AND the Ukrainian resource file, or a guest reads a raw key.
public sealed class BookingErrorKeysTests : FlowOSTestContext
{
    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Tables = new(StringComparer.Ordinal)
    {
        ["VenuelessGuest"] = BookingErrorKeys.VenuelessGuest,
        ["BookingGuest"] = BookingErrorKeys.BookingGuest,
        ["WidgetRefusal"] = BookingErrorKeys.WidgetRefusal,
    };

    private static readonly Dictionary<string, int> RecordedRowCounts = new(StringComparer.Ordinal)
    {
        ["VenuelessGuest"] = 14,
        ["BookingGuest"] = 15,
        ["WidgetRefusal"] = 19,
    };

    public static TheoryData<string, string, string> Recorded => new()
    {
        { "VenuelessGuest", "account.phone_key_invalid", "Booking.Guest.Error.PhoneInvalid" },
        { "VenuelessGuest", "booking.guest_name_required", "Booking.Guest.Error.NameRequired" },
        { "VenuelessGuest", "otp_code_required", "Booking.Guest.Error.OtpCodeRequired" },
        { "VenuelessGuest", "auth.sms_provider_not_configured", "Booking.Guest.Error.OtpUnavailable" },
        { "VenuelessGuest", "auth.phone_otp_send_failed", "Booking.Guest.Error.OtpSendFailed" },
        { "VenuelessGuest", "auth.phone_otp_not_found", "Booking.Guest.Error.OtpNotFound" },
        { "VenuelessGuest", "auth.phone_otp_already_used", "Booking.Guest.Error.OtpAlreadyUsed" },
        { "VenuelessGuest", "auth.phone_otp_expired", "Booking.Guest.Error.OtpExpired" },
        { "VenuelessGuest", "auth.phone_otp_attempts_exceeded", "Booking.Guest.Error.OtpAttemptsExceeded" },
        { "VenuelessGuest", "auth.phone_otp_incorrect", "Booking.Guest.Error.OtpIncorrect" },
        { "VenuelessGuest", "create_failed", "Booking.Guest.Error.CreateFailed" },
        { "VenuelessGuest", "phone_held_by_another_sign_in", "Booking.Guest.Error.PhoneHeldElsewhere" },
        { "VenuelessGuest", "phone_split_across_accounts", "Booking.Guest.Error.PhoneSplit" },
        { "VenuelessGuest", "guest_rate_limited", "Booking.Guest.Error.RateLimited" },
        { "BookingGuest", "account.phone_key_invalid", "Booking.Guest.Error.PhoneInvalid" },
        { "BookingGuest", "booking.guest_name_required", "Booking.Guest.Error.NameRequired" },
        { "BookingGuest", "booking.guest_email_invalid", "Booking.Guest.Error.EmailInvalid" },
        { "BookingGuest", "otp_code_required", "Booking.Guest.Error.OtpCodeRequired" },
        { "BookingGuest", "auth.sms_provider_not_configured", "Booking.Guest.Error.OtpUnavailable" },
        { "BookingGuest", "auth.phone_otp_send_failed", "Booking.Guest.Error.OtpSendFailed" },
        { "BookingGuest", "auth.phone_otp_not_found", "Booking.Guest.Error.OtpNotFound" },
        { "BookingGuest", "auth.phone_otp_already_used", "Booking.Guest.Error.OtpAlreadyUsed" },
        { "BookingGuest", "auth.phone_otp_expired", "Booking.Guest.Error.OtpExpired" },
        { "BookingGuest", "auth.phone_otp_attempts_exceeded", "Booking.Guest.Error.OtpAttemptsExceeded" },
        { "BookingGuest", "auth.phone_otp_incorrect", "Booking.Guest.Error.OtpIncorrect" },
        { "BookingGuest", "create_failed", "Booking.Guest.Error.CreateFailed" },
        { "BookingGuest", "phone_held_by_another_sign_in", "Booking.Guest.Error.PhoneHeldElsewhere" },
        { "BookingGuest", "phone_split_across_accounts", "Booking.Guest.Error.PhoneSplit" },
        { "BookingGuest", "guest_rate_limited", "Booking.Guest.Error.RateLimited" },
        { "WidgetRefusal", "booking.class_is_full", "Widget.Refusal.Full" },
        { "WidgetRefusal", "booking.slot_not_open_for_booking", "Widget.Refusal.Closed" },
        { "WidgetRefusal", "booking.class_already_started", "Widget.Refusal.Closed" },
        { "WidgetRefusal", "booking.duplicate_active_booking", "Widget.Refusal.Duplicate" },
        { "WidgetRefusal", "booking.instructor_cannot_book_own_class", "Widget.Refusal.Instructor" },
        { "WidgetRefusal", "tenant.suspended", "Widget.Refusal.Studio" },
        { "WidgetRefusal", "tenant.booking_not_open", "Widget.Refusal.Studio" },
        { "WidgetRefusal", "account.phone_key_invalid", "Booking.Guest.Error.PhoneInvalid" },
        { "WidgetRefusal", "booking.guest_name_required", "Booking.Guest.Error.NameRequired" },
        { "WidgetRefusal", "otp_code_required", "Booking.Guest.Error.OtpCodeRequired" },
        { "WidgetRefusal", "guest_rate_limited", "Booking.Guest.Error.RateLimited" },
        { "WidgetRefusal", "widget.phone_proof_expired", "Widget.Refusal.ProofExpired" },
        { "WidgetRefusal", "auth.sms_provider_not_configured", "Widget.Refusal.SendFailed" },
        { "WidgetRefusal", "auth.phone_otp_send_failed", "Widget.Refusal.SendFailed" },
        { "WidgetRefusal", "auth.phone_otp_not_found", "Booking.Guest.Error.OtpNotFound" },
        { "WidgetRefusal", "auth.phone_otp_already_used", "Booking.Guest.Error.OtpAlreadyUsed" },
        { "WidgetRefusal", "auth.phone_otp_expired", "Booking.Guest.Error.OtpExpired" },
        { "WidgetRefusal", "auth.phone_otp_attempts_exceeded", "Booking.Guest.Error.OtpAttemptsExceeded" },
        { "WidgetRefusal", "auth.phone_otp_incorrect", "Booking.Guest.Error.OtpIncorrect" },
    };

    [Theory]
    [MemberData(nameof(Recorded))]
    public void EveryRecordedCode_ResolvesToItsRecordedKey(string table, string code, string key)
    {
        Assert.Equal(key, BookingErrorKeys.KeyFor(Tables[table], code));
    }

    [Theory]
    [InlineData("VenuelessGuest")]
    [InlineData("BookingGuest")]
    [InlineData("WidgetRefusal")]
    public void ATable_HasNoRowThatWasNotRecorded(string table)
    {
        Assert.Equal(RecordedRowCounts[table], Tables[table].Count);
    }

    // The two codes whose text takes a parameter stay arms of the pages: a row for either would answer without the number or the address.
    [Theory]
    [InlineData("phone_claim_sent")]
    [InlineData("not_a_code")]
    [InlineData("")]
    public void AGuestCodeWithNoPlainText_HasNoKey(string code)
    {
        Assert.Null(BookingErrorKeys.KeyFor(BookingErrorKeys.VenuelessGuest, code));
        Assert.Null(BookingErrorKeys.KeyFor(BookingErrorKeys.BookingGuest, code));
    }

    [Fact]
    public void TheBookingPageGuestTable_IsTheVenuelessOneAndTheEmailRow()
    {
        Assert.All(BookingErrorKeys.VenuelessGuest, row => Assert.Equal(row.Value, BookingErrorKeys.BookingGuest[row.Key]));
        Assert.Equal("Booking.Guest.Error.EmailInvalid", BookingErrorKeys.BookingGuest["booking.guest_email_invalid"]);
        Assert.False(BookingErrorKeys.VenuelessGuest.ContainsKey("booking.guest_email_invalid"));
    }

    [Theory]
    [InlineData("not_a_code")]
    [InlineData("")]
    [InlineData("booking.something_new")]
    public void AnUnknownWidgetCode_IsTheGenericRefusal(string code)
    {
        Assert.Equal("Widget.Refusal.Generic", BookingErrorKeys.WidgetRefusalFor(code));
    }

    [Fact]
    public void EveryKeyOfEveryTable_ExistsInTheNeutralAndTheUkrainianResource()
    {
        var localizer = Services.GetRequiredService<IStringLocalizer<PublicResource>>();
        var keys = Tables.Values.SelectMany(t => t.Values).Append(BookingErrorKeys.WidgetGenericRefusal).Distinct(StringComparer.Ordinal).ToList();

        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
            var neutral = localizer.GetAllStrings(includeParentCultures: false).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);

            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            var ukrainian = localizer.GetAllStrings(includeParentCultures: false).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);

            Assert.Empty(keys.Where(k => !neutral.Contains(k)).Select(k => "neutral: " + k));
            Assert.Empty(keys.Where(k => !ukrainian.Contains(k)).Select(k => "uk: " + k));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
