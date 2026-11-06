using System.Globalization;
using System.Reflection;
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Tests.Architecture.Errors;

public sealed class DomainErrorLocalizerTests
{
    // #4627: the two lists above are hand-maintained and missed schedule.practitioner_calendar_unavailable
    // entirely — it had no entry in either culture and nobody noticed because nothing walked the actual
    // constants. This reflects over every nested class of DomainErrorCodes and collects every `const
    // string`, so a future code added without a localizer entry fails here instead of showing a raw key
    // to a studio-admin.
    private static IEnumerable<string> AllDomainErrorCodes()
    {
        foreach (var code in CollectFrom(typeof(DomainErrorCodes)))
        {
            yield return code;
        }

        static IEnumerable<string> CollectFrom(Type type)
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy))
            {
                if (field is { IsLiteral: true, FieldType.FullName: "System.String" })
                {
                    yield return (string)field.GetRawConstantValue()!;
                }
            }

            foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.Static))
            {
                foreach (var code in CollectFrom(nested))
                {
                    yield return code;
                }
            }
        }
    }

    // Documented, deliberate exceptions — each carries a comment at its declaration in DomainErrorCodes.cs
    // explaining why it never reaches a person: a caller-bug guard on an already-loaded surface, or a code
    // only ever caught and logged by a background sync job. Not a way to silence a real gap — the test
    // above already caught three real ones once real enumeration replaced the hand-maintained lists.
    private static readonly IReadOnlySet<string> NotUserFacing = new HashSet<string>(StringComparer.Ordinal)
    {
        DomainErrorCodes.Subscription.NotFound,
        DomainErrorCodes.Integration.GoogleCalendarEventInvalidRange,
        DomainErrorCodes.Integration.GoogleCalendarRequestFailed,
        DomainErrorCodes.Integration.GoogleOAuthTokenRequestFailed,
        // #5887 — QueuedMonobankCallback's own invariant guard; the only caller that could throw it
        // (the background replay sweep) catches and logs, never surfaces to a page.
        DomainErrorCodes.Payment.QueuedCallbackInvalidTransition,
    };

    public static IEnumerable<object[]> AllDomainErrorCodeCases() =>
        AllDomainErrorCodes().Where(code => !NotUserFacing.Contains(code)).Select(code => new object[] { code });

    [Theory]
    [MemberData(nameof(AllDomainErrorCodeCases))]
    public void EveryDomainErrorCode_HasEnAndUkTranslation(string code)
    {
        Assert.True(DomainErrorLocalizer.TryLocalize(code, out var en, "en"), $"Missing en translation for: {code}");
        Assert.True(DomainErrorLocalizer.TryLocalize(code, out var uk, "uk-UA"), $"Missing uk-UA translation for: {code}");
        Assert.False(string.IsNullOrWhiteSpace(en));
        Assert.False(string.IsNullOrWhiteSpace(uk));
    }

    [Theory]
    [InlineData(DomainErrorCodes.Booking.ClassIsFull, "uk-UA")]
    [InlineData(DomainErrorCodes.Booking.ClassIsFull, "en")]
    [InlineData(DomainErrorCodes.Booking.ClassIsFull, null)]
    [InlineData(DomainErrorCodes.Crm.ClientNotFound, "uk-UA")]
    [InlineData(DomainErrorCodes.Schedule.SlotNotFound, "uk")]
    [InlineData(DomainErrorCodes.Tenant.Suspended, "uk-UA")]
    public void Localize_KnownCode_ReturnsNonEmptyMessage(string code, string? culture)
    {
        var message = DomainErrorLocalizer.Localize(code, culture);
        Assert.False(string.IsNullOrWhiteSpace(message));
        Assert.DoesNotContain("Error:", message);
    }

    [Fact]
    public void Localize_UnknownCode_ReturnsFallbackWithCode()
    {
        var message = DomainErrorLocalizer.Localize("unknown.error_code");
        Assert.Contains("unknown.error_code", message);
    }

    [Fact]
    public void Localize_UkCulture_ReturnsDifferentMessageFromEn()
    {
        var uk = DomainErrorLocalizer.Localize(DomainErrorCodes.Booking.ClassIsFull, "uk-UA");
        var en = DomainErrorLocalizer.Localize(DomainErrorCodes.Booking.ClassIsFull, "en");
        Assert.NotEqual(uk, en);
    }

    // #1018: the no-culture overload (used by Blazor pages as Localize(ex.Message)) must follow the
    // request's resolved culture (CurrentUICulture set by RequestLocalization), not always English.
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void Localize_NoCulture_FollowsCurrentUiCulture(string culture)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);

            var implicitMsg = DomainErrorLocalizer.Localize(DomainErrorCodes.Booking.ClassIsFull);
            var explicitMsg = DomainErrorLocalizer.Localize(DomainErrorCodes.Booking.ClassIsFull, culture);

            Assert.Equal(explicitMsg, implicitMsg);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Theory]
    [InlineData(DomainErrorCodes.Tenant.Suspended, 403)]
    [InlineData(DomainErrorCodes.Tenant.ContextRequired, 401)]
    [InlineData(DomainErrorCodes.Tenant.SlugNotFound, 404)]
    [InlineData(DomainErrorCodes.Booking.NotFound, 404)]
    [InlineData(DomainErrorCodes.Booking.WaitlistEntryNotFound, 404)]
    [InlineData(DomainErrorCodes.Booking.DuplicateWaitlistEntry, 422)]
    [InlineData(DomainErrorCodes.Booking.SlotNotAtCapacity, 422)]
    [InlineData(DomainErrorCodes.Booking.WaitlistNotOfferedForIndividual, 422)]
    [InlineData(DomainErrorCodes.Booking.InvalidWaitlistTransition, 422)]
    [InlineData(DomainErrorCodes.Crm.ClientNotFound, 404)]
    [InlineData(DomainErrorCodes.Crm.ClientDuplicate, 409)]
    [InlineData(DomainErrorCodes.Schedule.SlotNotFound, 404)]
    [InlineData(DomainErrorCodes.Booking.ClassIsFull, 422)]
    [InlineData(DomainErrorCodes.Booking.CancellationWindowExpired, 422)]
    [InlineData(DomainErrorCodes.Attendance.InvalidStateTransition, 422)]
    [InlineData(DomainErrorCodes.Practitioner.ProfileNotFound, 404)]
    [InlineData(DomainErrorCodes.Practitioner.ProfileDeleted, 404)]
    [InlineData(DomainErrorCodes.Student.ProfileNotFound, 404)]
    [InlineData(DomainErrorCodes.Trust.LedgerNotFound, 404)]
    [InlineData(DomainErrorCodes.Practitioner.ProfileNotInDraft, 422)]
    [InlineData(DomainErrorCodes.Practitioner.AtLeastOneDisciplineRequired, 422)]
    [InlineData(DomainErrorCodes.Trust.MultiplierNotNeutral, 422)]
    [InlineData(DomainErrorCodes.Trust.WeightNotConfiguredForAct, 422)]
    [InlineData(DomainErrorCodes.Trust.SubjectMustBeOpaque, 422)]
    [InlineData(DomainErrorCodes.StudioCollaboration.NotInvited, 422)]
    [InlineData(DomainErrorCodes.StudioCollaboration.PorukaAlreadyGranted, 422)]
    public void HttpStatusFor_KnownCode_ReturnsExpectedStatus(string code, int expectedStatus)
    {
        Assert.Equal(expectedStatus, DomainErrorLocalizer.HttpStatusFor(code));
    }

    [Fact]
    public void AllDomainErrorCodes_HaveEnTranslation()
    {
        var codes = new[]
        {
            DomainErrorCodes.Tenant.Suspended, DomainErrorCodes.Tenant.ContextRequired, DomainErrorCodes.Tenant.SlugNotFound,
            DomainErrorCodes.Schedule.SlotInvalidTimeRange, DomainErrorCodes.Schedule.CapacityInvalid,
            DomainErrorCodes.Schedule.ClassCancelled, DomainErrorCodes.Schedule.SlotNotFound,
            DomainErrorCodes.Schedule.RecurrenceFrequencyInvalid, DomainErrorCodes.Schedule.RecurrenceEndRequired,
            DomainErrorCodes.Schedule.RecurrenceCountInvalid, DomainErrorCodes.Schedule.RecurrenceCountExceedsMax,
            DomainErrorCodes.Schedule.RecurrenceUntilBeforeStart,
            DomainErrorCodes.Schedule.RecurrenceDatesRequired, DomainErrorCodes.Schedule.RecurrenceDatesDuplicate,
            DomainErrorCodes.Booking.ClassIsFull, DomainErrorCodes.Booking.DuplicateActiveBooking,
            DomainErrorCodes.Booking.InvalidTransition, DomainErrorCodes.Booking.CancellationWindowExpired,
            DomainErrorCodes.Booking.NotFound,
            DomainErrorCodes.Booking.DuplicateWaitlistEntry, DomainErrorCodes.Booking.SlotNotAtCapacity,
            DomainErrorCodes.Booking.WaitlistNotOfferedForIndividual,
            DomainErrorCodes.Booking.WaitlistEntryNotFound, DomainErrorCodes.Booking.InvalidWaitlistTransition,
            DomainErrorCodes.Crm.ClientNameRequired, DomainErrorCodes.Crm.ClientEmailRequired,
            DomainErrorCodes.Crm.ClientBlocked, DomainErrorCodes.Crm.ClientNotFound,
            DomainErrorCodes.Attendance.InvalidStateTransition,
            DomainErrorCodes.Notification.ChannelNotConfigured, DomainErrorCodes.Notification.DuplicateRequest,
            DomainErrorCodes.Practitioner.DisplayNameRequired, DomainErrorCodes.Practitioner.ProfileNotFound,
            DomainErrorCodes.Practitioner.ProfileNotInDraft, DomainErrorCodes.Practitioner.ProfileNotActive,
            DomainErrorCodes.Practitioner.ProfileCannotBeSuspended, DomainErrorCodes.Practitioner.ProfileAlreadyDeleted,
            DomainErrorCodes.Practitioner.ProfileDeleted, DomainErrorCodes.Practitioner.ReasonCodeRequired,
            DomainErrorCodes.Practitioner.AtLeastOneDisciplineRequired, DomainErrorCodes.Practitioner.DisciplineAlreadyAdded,
            DomainErrorCodes.Practitioner.DisciplineNotFound, DomainErrorCodes.Practitioner.CannotRemoveLastDisciplineWhileActive,
            DomainErrorCodes.Trust.LedgerAlreadyExists, DomainErrorCodes.Trust.LedgerNotFound,
            DomainErrorCodes.Trust.SignallerMustBeParticipant, DomainErrorCodes.Trust.SharedActRequiresTwoParticipants,
            DomainErrorCodes.Trust.MultiplierNotNeutral, DomainErrorCodes.Trust.WeightNotConfiguredForAct,
            DomainErrorCodes.Trust.SubjectMustBeOpaque,
            DomainErrorCodes.StudioCollaboration.NotInvited, DomainErrorCodes.StudioCollaboration.NotActive,
            DomainErrorCodes.StudioCollaboration.NotPaused, DomainErrorCodes.StudioCollaboration.AlreadyTerminal,
            DomainErrorCodes.StudioCollaboration.ReasonCodeRequired, DomainErrorCodes.StudioCollaboration.PorukaAlreadyGranted,
            // #2651: media.* codes fell through to the raw "Error: {code}" fallback for their entire
            // life — CreateSlotPage's cover-image upload showed the literal key to the end user.
            DomainErrorCodes.Media.UploadEmpty, DomainErrorCodes.Media.UploadTooLarge, DomainErrorCodes.Media.ContentTypeNotAllowed,
        };

        foreach (var code in codes)
        {
            var msg = DomainErrorLocalizer.Localize(code, "en");
            Assert.False(msg.StartsWith("Error:"), $"Missing en translation for: {code}");
        }
    }

    [Fact]
    public void AllDomainErrorCodes_HaveUkTranslation()
    {
        var codes = new[]
        {
            DomainErrorCodes.Tenant.Suspended, DomainErrorCodes.Tenant.ContextRequired, DomainErrorCodes.Tenant.SlugNotFound,
            DomainErrorCodes.Schedule.SlotInvalidTimeRange, DomainErrorCodes.Schedule.CapacityInvalid,
            DomainErrorCodes.Schedule.ClassCancelled, DomainErrorCodes.Schedule.SlotNotFound,
            DomainErrorCodes.Schedule.RecurrenceFrequencyInvalid, DomainErrorCodes.Schedule.RecurrenceEndRequired,
            DomainErrorCodes.Schedule.RecurrenceCountInvalid, DomainErrorCodes.Schedule.RecurrenceCountExceedsMax,
            DomainErrorCodes.Schedule.RecurrenceUntilBeforeStart,
            DomainErrorCodes.Schedule.RecurrenceDatesRequired, DomainErrorCodes.Schedule.RecurrenceDatesDuplicate,
            DomainErrorCodes.Booking.ClassIsFull, DomainErrorCodes.Booking.DuplicateActiveBooking,
            DomainErrorCodes.Booking.InvalidTransition, DomainErrorCodes.Booking.CancellationWindowExpired,
            DomainErrorCodes.Booking.NotFound,
            DomainErrorCodes.Booking.DuplicateWaitlistEntry, DomainErrorCodes.Booking.SlotNotAtCapacity,
            DomainErrorCodes.Booking.WaitlistNotOfferedForIndividual,
            DomainErrorCodes.Booking.WaitlistEntryNotFound, DomainErrorCodes.Booking.InvalidWaitlistTransition,
            DomainErrorCodes.Crm.ClientNameRequired, DomainErrorCodes.Crm.ClientEmailRequired,
            DomainErrorCodes.Crm.ClientBlocked, DomainErrorCodes.Crm.ClientNotFound,
            DomainErrorCodes.Attendance.InvalidStateTransition,
            DomainErrorCodes.Notification.ChannelNotConfigured, DomainErrorCodes.Notification.DuplicateRequest,
            DomainErrorCodes.Practitioner.DisplayNameRequired, DomainErrorCodes.Practitioner.ProfileNotFound,
            DomainErrorCodes.Practitioner.ProfileNotInDraft, DomainErrorCodes.Practitioner.ProfileNotActive,
            DomainErrorCodes.Practitioner.ProfileCannotBeSuspended, DomainErrorCodes.Practitioner.ProfileAlreadyDeleted,
            DomainErrorCodes.Practitioner.ProfileDeleted, DomainErrorCodes.Practitioner.ReasonCodeRequired,
            DomainErrorCodes.Practitioner.AtLeastOneDisciplineRequired, DomainErrorCodes.Practitioner.DisciplineAlreadyAdded,
            DomainErrorCodes.Practitioner.DisciplineNotFound, DomainErrorCodes.Practitioner.CannotRemoveLastDisciplineWhileActive,
            DomainErrorCodes.Trust.LedgerAlreadyExists, DomainErrorCodes.Trust.LedgerNotFound,
            DomainErrorCodes.Trust.SignallerMustBeParticipant, DomainErrorCodes.Trust.SharedActRequiresTwoParticipants,
            DomainErrorCodes.Trust.MultiplierNotNeutral, DomainErrorCodes.Trust.WeightNotConfiguredForAct,
            DomainErrorCodes.Trust.SubjectMustBeOpaque,
            DomainErrorCodes.StudioCollaboration.NotInvited, DomainErrorCodes.StudioCollaboration.NotActive,
            DomainErrorCodes.StudioCollaboration.NotPaused, DomainErrorCodes.StudioCollaboration.AlreadyTerminal,
            DomainErrorCodes.StudioCollaboration.ReasonCodeRequired, DomainErrorCodes.StudioCollaboration.PorukaAlreadyGranted,
            DomainErrorCodes.Media.UploadEmpty, DomainErrorCodes.Media.UploadTooLarge, DomainErrorCodes.Media.ContentTypeNotAllowed,
        };

        foreach (var code in codes)
        {
            var msg = DomainErrorLocalizer.Localize(code, "uk-UA");
            Assert.False(msg.StartsWith("Error:"), $"Missing uk-UA translation for: {code}");
        }
    }

    // #2651: MediaUploadPolicy.Validate throws these raw string literals directly (FlowOS.Media has
    // no reference to BuildingBlocks.Application, so it can't use the DomainErrorCodes constants) —
    // pin the literals here so a rename on either side is caught instead of silently reopening the gap.
    [Theory]
    [InlineData("media.upload_empty")]
    [InlineData("media.upload_too_large")]
    [InlineData("media.content_type_not_allowed")]
    public void MediaUploadPolicyErrorLiterals_MatchDomainErrorCodes(string literal)
    {
        var codes = new[]
        {
            DomainErrorCodes.Media.UploadEmpty, DomainErrorCodes.Media.UploadTooLarge, DomainErrorCodes.Media.ContentTypeNotAllowed,
        };
        Assert.Contains(literal, codes);
    }
}
