// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Errors;

/// <summary>
/// Which field of a form a domain error belongs to (D45-V8, DEC-348, #7650). A domain refusal is thrown as an
/// <see cref="InvalidOperationException"/> carrying a dot-namespaced key; a form that catches it asks
/// <see cref="FieldOf"/> and, when the key belongs to a field it draws, puts the localised text UNDER that field
/// instead of in a general message above the buttons — the person sees which line to fix.
/// </summary>
/// <remarks>
/// EVERY key of <see cref="DomainErrorCodes"/> has an entry, either a field or <see cref="Names.General"/>, and a test
/// enforces it: a new code cannot be added without someone deciding which it is. The names are LOGICAL
/// (<c>"price"</c>, <c>"name"</c>) and the form maps them to its own inputs — two forms may call their price
/// property differently, and one key must still reach both. <see cref="Names.General"/> is a decision, not a gap:
/// a state refusal («already cancelled»), a missing record, a forbidden actor or a provider fault belongs to no input.
/// The text itself is <see cref="DomainErrorLocalizer"/>'s — one dictionary of words for the client and the server
/// checks (D45-V8).
/// </remarks>
public static class DomainErrorFields
{
    public static class Names
    {
        public const string Amenities = "amenities";
        public const string Nearby = "nearby";
        public const string PowerOutageQueue = "power_outage_queue";
        public const string UnderName = "under_name";
        public const string Amount = "amount";
        public const string Body = "body";
        public const string ChangeSummary = "change_summary";
        public const string CancellationWindow = "cancellation_window";
        public const string Capacity = "capacity";
        public const string Contact = "contact";
        public const string Disciplines = "disciplines";
        public const string EffectiveDate = "effective_date";
        public const string Email = "email";
        public const string File = "file";
        public const string Gallery = "gallery";
        public const string General = "general";
        public const string Hall = "hall";
        public const string Instructor = "instructor";
        public const string Link = "link";
        public const string Logo = "logo";
        public const string Name = "name";
        public const string Note = "note";
        public const string Phone = "phone";
        public const string PracticeSince = "practice_since";
        public const string DisciplineSinceYear = "discipline_since_year";
        public const string DisciplineCredential = "discipline_credential";
        public const string Price = "price";
        public const string Quantity = "quantity";
        public const string Pause = "pause";
        public const string FirstVisitStart = "first_visit_start";
        public const string GiftMonths = "gift_months";
        public const string Reason = "reason";
        public const string Recurrence = "recurrence";
        public const string Slug = "slug";
        public const string Stock = "stock";
        public const string Time = "time";
        public const string Title = "title";
        public const string Translation = "translation";
        public const string Validity = "validity";
        public const string Visits = "visits";
    }

    /// <summary>The logical field of <paramref name="code"/>, or null for a general error and for a key nobody classified.</summary>
    public static string? FieldOf(string? code)
        => code is not null && Map.TryGetValue(code, out var field) && field != Names.General ? field : null;

    /// <summary>True when <paramref name="code"/> has been decided — a field or <see cref="Names.General"/>.</summary>
    public static bool IsClassified(string? code) => code is not null && Map.ContainsKey(code);

    private static readonly IReadOnlyDictionary<string, string> Map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        // Tenant
        [DomainErrorCodes.Tenant.Suspended] = Names.General,
        [DomainErrorCodes.Content.ClosingActionRequired] = Names.General,
        [DomainErrorCodes.Content.BlocksRequired] = Names.General,
        [DomainErrorCodes.Content.TitleRequired] = Names.General,
        [DomainErrorCodes.Content.SlugTaken] = Names.General,
        [DomainErrorCodes.Content.SlugInvalid] = Names.General,
        [DomainErrorCodes.Content.InvalidStatusTransition] = Names.General,
        [DomainErrorCodes.Content.PageNotFound] = Names.General,
        [DomainErrorCodes.Content.NotFound] = Names.General,
        [DomainErrorCodes.Content.BlockUnknownType] = Names.General,
        [DomainErrorCodes.Content.BlockInvalidHeadingLevel] = Names.General,
        [DomainErrorCodes.Content.BlockTextTooLong] = Names.General,
        [DomainErrorCodes.Content.BlockImageAltTooLong] = Names.General,
        [DomainErrorCodes.Content.BlockImageCaptionTooLong] = Names.General,
        [DomainErrorCodes.Content.BlockCtaLabelTooLong] = Names.General,
        [DomainErrorCodes.Content.BlockUrlTooLong] = Names.General,
        [DomainErrorCodes.Content.BlockCtaLiteralTelForbidden] = Names.General,
        [DomainErrorCodes.LeaderAdd.NotLeader] = Names.General,
        [DomainErrorCodes.LeaderAdd.ClassStarted] = Names.General,
        [DomainErrorCodes.LeaderAdd.ClassCancelled] = Names.General,
        [DomainErrorCodes.LeaderAdd.StudentNotInList] = Names.General,
        [DomainErrorCodes.LeaderAdd.NameRequired] = Names.Name,
        [DomainErrorCodes.LeaderAdd.PhoneInvalid] = Names.Phone,
        // DEC-295 item 1 (#7538) — a refusal of the state (the last way in stays), not of a field.
        [DomainErrorCodes.SignIn.LastWay] = Names.General,
        [DomainErrorCodes.SignIn.PrimaryWay] = Names.General,
        [DomainErrorCodes.LeaderAdd.PhoneAmbiguous] = Names.Phone,
        [DomainErrorCodes.LeaderAdd.RateLimited] = Names.General,
        [DomainErrorCodes.LeaderAdd.NothingChosen] = Names.General,
        [DomainErrorCodes.Tenant.ContextRequired] = Names.General,
        [DomainErrorCodes.Tenant.SlugNotFound] = Names.General,
        [DomainErrorCodes.Tenant.InvalidTelephone] = Names.Phone,
        [DomainErrorCodes.Tenant.BookingNotOpen] = Names.General,
        [DomainErrorCodes.Tenant.LogoRefRequired] = Names.Logo,
        [DomainErrorCodes.Tenant.InvalidBillingContactEmail] = Names.Email,
        [DomainErrorCodes.Tenant.SocialLinkInvalid] = Names.Link,
        [DomainErrorCodes.Tenant.GalleryItemInvalid] = Names.Gallery,
        [DomainErrorCodes.Tenant.GalleryFull] = Names.Gallery,
        [DomainErrorCodes.Tenant.ReasonRequired] = Names.Reason,
        [DomainErrorCodes.Tenant.GalleryItemExists] = Names.Gallery,
        [DomainErrorCodes.Tenant.GalleryItemNotFound] = Names.General,
        [DomainErrorCodes.Tenant.InvalidCancellationWindow] = Names.CancellationWindow,

        // Place
        [DomainErrorCodes.Place.DisciplineUnknown] = Names.Disciplines,
        [DomainErrorCodes.Place.AmenityUnknown] = Names.Amenities,
        [DomainErrorCodes.Place.AmenityDuplicate] = Names.Amenities,
        [DomainErrorCodes.Place.AmenityKeyInvalid] = Names.Amenities,
        [DomainErrorCodes.Place.AmenityDetailMismatch] = Names.Amenities,
        [DomainErrorCodes.Place.AmenityDetailAmbiguous] = Names.Amenities,
        [DomainErrorCodes.Place.AmenityHoursInvalid] = Names.Amenities,
        [DomainErrorCodes.Place.AmenityFloorInvalid] = Names.Amenities,
        [DomainErrorCodes.Place.AmenityShelterMinutesInvalid] = Names.Amenities,
        [DomainErrorCodes.Place.AmenityShelterIncomplete] = Names.Amenities,
        [DomainErrorCodes.Place.AmenityShelterTransferInvalid] = Names.Amenities,
        [DomainErrorCodes.Place.AmenityShelterOutcomeInvalid] = Names.Amenities,
        [DomainErrorCodes.Place.AmenityTextInvalid] = Names.Amenities,
        [DomainErrorCodes.Place.AmenityChoiceUnknown] = Names.Amenities,
        [DomainErrorCodes.Place.OwnAmenityTextRequired] = Names.Amenities,
        [DomainErrorCodes.Place.OwnAmenityTextTooLong] = Names.Amenities,
        [DomainErrorCodes.Place.OwnAmenitiesLimit] = Names.Amenities,
        [DomainErrorCodes.Place.OwnAmenityDuplicate] = Names.Amenities,
        [DomainErrorCodes.Place.NearbyKindInvalid] = Names.Nearby,
        [DomainErrorCodes.Place.NearbyDuplicate] = Names.Nearby,
        [DomainErrorCodes.Place.NearbyDistanceRequired] = Names.Nearby,
        [DomainErrorCodes.Place.NearbyDistanceAmbiguous] = Names.Nearby,
        [DomainErrorCodes.Place.NearbyMetresInvalid] = Names.Nearby,
        [DomainErrorCodes.Place.NearbyPlaceInvalid] = Names.Nearby,
        [DomainErrorCodes.Place.PowerOutageQueueInvalid] = Names.PowerOutageQueue,
        [DomainErrorCodes.Place.UnderNameLimit] = Names.UnderName,
        [DomainErrorCodes.Place.UnderNameDuplicate] = Names.UnderName,
        [DomainErrorCodes.Place.UnderNameKeyUnknown] = Names.UnderName,
        [DomainErrorCodes.Place.OwnAmenityGroupUnknown] = Names.Amenities,

        // Conversations
        [DomainErrorCodes.Conversations.MessageEmpty] = Names.Body,
        [DomainErrorCodes.Conversations.MessageTooLong] = Names.Body,
        [DomainErrorCodes.Conversations.ContextInvalid] = Names.General,
        [DomainErrorCodes.Conversations.ContextNotPermitted] = Names.General,
        [DomainErrorCodes.Conversations.TooManyRecipients] = Names.General,
        [DomainErrorCodes.Conversations.TemplateTitleEmpty] = Names.General,
        [DomainErrorCodes.Conversations.TemplateTitleTooLong] = Names.General,
        [DomainErrorCodes.Conversations.TemplateSubstitutionUnknown] = Names.General,
        [DomainErrorCodes.Conversations.TemplateTitleTaken] = Names.General,
        [DomainErrorCodes.Conversations.TemplateLimitReached] = Names.General,
        [DomainErrorCodes.Conversations.TemplateNotFound] = Names.General,
        [DomainErrorCodes.Conversations.NoBasis] = Names.General,
        [DomainErrorCodes.Conversations.ParticipantDeleted] = Names.General,
        [DomainErrorCodes.Conversations.InvalidParties] = Names.General,
        [DomainErrorCodes.Conversations.NotASupportThread] = Names.General,
        [DomainErrorCodes.Conversations.WelcomeKindUnknown] = Names.General,
        [DomainErrorCodes.Gift.Invalid] = Names.General,
        [DomainErrorCodes.Gift.CodeInvalid] = Names.General,
        [DomainErrorCodes.Gift.NotFound] = Names.General,
        [DomainErrorCodes.Gift.PlanNameInvalid] = Names.General,
        [DomainErrorCodes.Gift.RecipientNameInvalid] = Names.General,
        [DomainErrorCodes.Gift.WishTooLong] = Names.General,
        [DomainErrorCodes.Gift.ValidMonthsInvalid] = Names.General,
        [DomainErrorCodes.Gift.AlreadyActivated] = Names.General,
        [DomainErrorCodes.Gift.Expired] = Names.General,
        [DomainErrorCodes.Gift.Refunded] = Names.General,
        [DomainErrorCodes.Gift.NotIssued] = Names.General,
        [DomainErrorCodes.Gift.NotDue] = Names.General,
        [DomainErrorCodes.Gamification.RuleLimitReached] = Names.General,
        [DomainErrorCodes.Gamification.RuleNotFound] = Names.General,
        [DomainErrorCodes.Gamification.RuleNotActive] = Names.General,
        [DomainErrorCodes.Gamification.RuleThresholdInvalid] = Names.Quantity,
        [DomainErrorCodes.Gamification.RuleValueInvalid] = Names.Amount,
        [DomainErrorCodes.Gamification.RuleBadgeRequired] = Names.Name,
        [DomainErrorCodes.Gamification.BadgeNameInvalid] = Names.Name,
        [DomainErrorCodes.Gamification.BadgeIconInvalid] = Names.General,
        [DomainErrorCodes.Gamification.BadgeDescriptionTooLong] = Names.Note,
        [DomainErrorCodes.Conversations.InvalidTaskNumber] = Names.General,
        [DomainErrorCodes.Conversations.BasisMismatch] = Names.General,
        [DomainErrorCodes.Conversations.NotAParticipant] = Names.General,
        [DomainErrorCodes.Conversations.TeamTooManyMentions] = Names.General,
        [DomainErrorCodes.Conversations.TeamNotifyLevelUnknown] = Names.General,
        [DomainErrorCodes.Conversations.AuthorNotAuthorisedForSpace] = Names.General,

        // Schedule
        [DomainErrorCodes.Schedule.SlotInvalidTimeRange] = Names.Time,
        [DomainErrorCodes.Schedule.SlotStartInPast] = Names.Time,
        [DomainErrorCodes.Schedule.CapacityInvalid] = Names.Capacity,
        [DomainErrorCodes.Schedule.ClassCancelled] = Names.General,
        [DomainErrorCodes.Schedule.ClassAlreadyOnline] = Names.General,
        [DomainErrorCodes.Schedule.NoLeaseForHall] = Names.General,
        [DomainErrorCodes.Schedule.OnlineLinkRequired] = Names.Link,
        [DomainErrorCodes.Schedule.MeetingLinkRequiresOnline] = Names.Link,
        [DomainErrorCodes.Schedule.OnlineClassHasNoVenue] = Names.General,
        [DomainErrorCodes.Schedule.HybridClassRequiresPlace] = Names.General,
        [DomainErrorCodes.Schedule.PlaceRequired] = Names.General,
        [DomainErrorCodes.Schedule.SlotHasAVenue] = Names.General,
        [DomainErrorCodes.Schedule.AlarmRequiresPlace] = Names.General,
        [DomainErrorCodes.Schedule.SlotAlreadyPaused] = Names.General,
        [DomainErrorCodes.Schedule.SlotNotOpenForPause] = Names.General,
        [DomainErrorCodes.Schedule.SlotNotOpenable] = Names.General,
        [DomainErrorCodes.Schedule.SlotNotPaused] = Names.General,
        [DomainErrorCodes.Schedule.ResumeTimeInPast] = Names.General,
        [DomainErrorCodes.Schedule.SlotNotOpenForAlarm] = Names.General,
        [DomainErrorCodes.Schedule.SlotNotInAlarm] = Names.General,
        [DomainErrorCodes.Schedule.FormatLocked] = Names.General,
        [DomainErrorCodes.Schedule.SlotAlreadyEnded] = Names.General,
        [DomainErrorCodes.Schedule.SlotAlreadyStarted] = Names.General,
        [DomainErrorCodes.Schedule.MeetingLinkInvalid] = Names.Link,
        [DomainErrorCodes.Schedule.MeetingLinkTooLong] = Names.Link,
        [DomainErrorCodes.Schedule.SlotNotFound] = Names.General,
        [DomainErrorCodes.Schedule.SlotNotOpenForClaim] = Names.General,
        [DomainErrorCodes.Schedule.SlotAlreadyClaimed] = Names.General,
        [DomainErrorCodes.Schedule.SlotCapacityExceedsHall] = Names.Capacity,
        [DomainErrorCodes.Schedule.CapacityBelowBooked] = Names.Capacity,
        [DomainErrorCodes.Schedule.ConfidentialRequiresLeaderOwned] = Names.General,
        [DomainErrorCodes.Schedule.ConfidentialLocked] = Names.General,
        [DomainErrorCodes.Schedule.PriceNegative] = Names.Price,
        [DomainErrorCodes.Schedule.DisciplineRequired] = Names.Disciplines,
        [DomainErrorCodes.Schedule.RecurrenceFrequencyInvalid] = Names.Recurrence,
        [DomainErrorCodes.Schedule.RecurrenceEndRequired] = Names.Recurrence,
        [DomainErrorCodes.Schedule.RecurrenceCountInvalid] = Names.Recurrence,
        [DomainErrorCodes.Schedule.RecurrenceCountExceedsMax] = Names.Recurrence,
        [DomainErrorCodes.Schedule.RecurrenceUntilBeforeStart] = Names.Recurrence,
        [DomainErrorCodes.Schedule.RecurrenceDatesRequired] = Names.Recurrence,
        [DomainErrorCodes.Schedule.RecurrenceDatesDuplicate] = Names.Recurrence,
        [DomainErrorCodes.Schedule.HallUnavailable] = Names.Hall,
        [DomainErrorCodes.Schedule.WindowRented] = Names.Hall,
        [DomainErrorCodes.Schedule.InstructorUnavailable] = Names.Instructor,
        [DomainErrorCodes.Schedule.PractitionerCalendarUnavailable] = Names.General,
        [DomainErrorCodes.Schedule.ImportRowTooFewColumns] = Names.General,
        [DomainErrorCodes.Schedule.ImportTitleRequired] = Names.General,
        [DomainErrorCodes.Schedule.ImportDateUnparseable] = Names.General,
        [DomainErrorCodes.Schedule.ImportStartTimeUnparseable] = Names.General,
        [DomainErrorCodes.Schedule.ImportEndTimeUnparseable] = Names.General,
        [DomainErrorCodes.Schedule.ImportTimeRangeInvalid] = Names.General,
        [DomainErrorCodes.Schedule.ImportCapacityInvalid] = Names.General,
        [DomainErrorCodes.Schedule.ImportDisciplineRequired] = Names.General,
        [DomainErrorCodes.Schedule.ImportDisciplineUnknown] = Names.General,
        [DomainErrorCodes.Schedule.ImportPriceUnparseable] = Names.General,
        [DomainErrorCodes.Schedule.ImportRowNotCreated] = Names.General,
        [DomainErrorCodes.Schedule.ImportLeaderUnknown] = Names.Instructor,
        [DomainErrorCodes.Schedule.ImportRowIsHeader] = Names.General,
        [DomainErrorCodes.Schedule.IcsNotACalendar] = Names.General,
        [DomainErrorCodes.Schedule.IcsEventUnreadable] = Names.General,
        [DomainErrorCodes.Schedule.IcsAllDayEvent] = Names.General,
        [DomainErrorCodes.Schedule.IcsTimeZoneUnknown] = Names.General,
        [DomainErrorCodes.Schedule.IcsRecurrenceUnsupported] = Names.General,
        [DomainErrorCodes.Schedule.IcsTooManyOccurrences] = Names.General,

        // HostLease
        [DomainErrorCodes.HostLease.WindowInPast] = Names.Time,
        [DomainErrorCodes.HostLease.WindowTooFar] = Names.Time,
        // #7337 — the window is the booking's time; the rest are state refusals about the whole request.
        [DomainErrorCodes.HallRental.WindowInPast] = Names.Time,
        [DomainErrorCodes.HallRental.InvalidWindow] = Names.Time,
        [DomainErrorCodes.HallRental.WindowNotOnStep] = Names.Time,
        [DomainErrorCodes.HallRental.WindowBelowMinimum] = Names.Time,
        // #7981 — the evening window is a row of «Правила оренди».
        [DomainErrorCodes.RentalTerms.EveningWindowInvalid] = Names.Time,
        [DomainErrorCodes.RentalTerms.MinimumInvalid] = Names.General,
        [DomainErrorCodes.RentalTerms.EveningOutsideRentalHours] = Names.Time,
        [DomainErrorCodes.RentalTerms.ConfirmationInvalid] = Names.Time,
        [DomainErrorCodes.HallRental.WindowOutsideRentableHours] = Names.Time,
        [DomainErrorCodes.HallRental.HallNotRentable] = Names.General,
        [DomainErrorCodes.HallSearch.DurationInvalid] = Names.Time,
        [DomainErrorCodes.HallSearch.RadiusInvalid] = Names.General,
        [DomainErrorCodes.HallSearch.DateOutOfRange] = Names.Time,
        [DomainErrorCodes.HallSearch.PractitionerRequired] = Names.General,
        [DomainErrorCodes.HallRental.LandlordCannotMoveOnline] = Names.General,
        [DomainErrorCodes.HallRental.WindowTaken] = Names.General,
        [DomainErrorCodes.HallRental.OwnHall] = Names.General,
        [DomainErrorCodes.HallRental.NotFound] = Names.General,
        [DomainErrorCodes.HallRental.NotPending] = Names.General,
        [DomainErrorCodes.HallRental.AlreadyTerminal] = Names.General,
        [DomainErrorCodes.HallRental.WindowStarted] = Names.General,
        [DomainErrorCodes.HallRental.NotTheRequester] = Names.General,

        // #7422 — the hosting-request refusals a user can meet (DEC-249 D21-K1).
        [DomainErrorCodes.SlotHosting.NotFound] = Names.General,
        [DomainErrorCodes.SlotHosting.NotPending] = Names.General,
        [DomainErrorCodes.SlotHosting.WindowInPast] = Names.General,
        [DomainErrorCodes.SlotHosting.NotTheRequester] = Names.General,
        [DomainErrorCodes.SlotHosting.StudioNotAskable] = Names.General,

        // Trial (#11190)
        [DomainErrorCodes.Trial.NotEligibleForEventType] = Names.General,

        // Booking
        [DomainErrorCodes.Booking.ClassIsFull] = Names.General,
        [DomainErrorCodes.Booking.ConsentVersionInvalid] = Names.General,
        [DomainErrorCodes.Booking.ConsentChannelInvalid] = Names.General,
        [DomainErrorCodes.Booking.ConsentAlreadyRecorded] = Names.General,
        [DomainErrorCodes.Booking.DuplicateActiveBooking] = Names.General,
        [DomainErrorCodes.Booking.InvalidTransition] = Names.General,
        [DomainErrorCodes.Booking.CancellationWindowExpired] = Names.General,
        [DomainErrorCodes.Booking.ClassNotMovedOnline] = Names.General,
        [DomainErrorCodes.Booking.BookedAfterClassMovedOnline] = Names.General,
        [DomainErrorCodes.Booking.ClassLeaderNotReplaced] = Names.General,
        [DomainErrorCodes.Booking.BookedAfterLeaderReplaced] = Names.General,
        [DomainErrorCodes.Booking.NotFound] = Names.General,
        [DomainErrorCodes.Booking.StudentNoteTooLong] = Names.Note,
        [DomainErrorCodes.Booking.StudentNoteNotAllowed] = Names.General,
        [DomainErrorCodes.Booking.CancellationReasonRequired] = Names.Reason,
        [DomainErrorCodes.Booking.NotVenueless] = Names.General,
        [DomainErrorCodes.Booking.SlotNotFound] = Names.General,
        [DomainErrorCodes.Booking.ConfidentialClassHasNoClient] = Names.General,
        [DomainErrorCodes.Booking.CancelNotSlotOwner] = Names.General,
        [DomainErrorCodes.Booking.DuplicateWaitlistEntry] = Names.General,
        [DomainErrorCodes.Booking.SlotNotAtCapacity] = Names.General,
        [DomainErrorCodes.Booking.WaitlistNotOfferedForIndividual] = Names.General,
        [DomainErrorCodes.Booking.WaitlistEntryNotFound] = Names.General,
        [DomainErrorCodes.Booking.InvalidWaitlistTransition] = Names.General,

        // Crm
        [DomainErrorCodes.Crm.ClientNameRequired] = Names.Name,
        [DomainErrorCodes.Crm.ClientEmailRequired] = Names.Email,
        [DomainErrorCodes.Crm.ClientEmailInvalid] = Names.Email,
        [DomainErrorCodes.Crm.ClientPhoneInvalid] = Names.Phone,
        [DomainErrorCodes.Crm.ClientBlocked] = Names.General,
        [DomainErrorCodes.Crm.ClientNotFound] = Names.General,
        [DomainErrorCodes.Crm.MarketingConsentVersionInvalid] = Names.General,
        [DomainErrorCodes.Crm.MarketingConsentChannelInvalid] = Names.General,
        [DomainErrorCodes.Crm.ClientDuplicate] = Names.Email,
        [DomainErrorCodes.Crm.ClientPhoneDuplicate] = Names.Phone,
        [DomainErrorCodes.Crm.MergeSameClient] = Names.General,
        [DomainErrorCodes.Crm.MergeActorsDiffer] = Names.General,
        [DomainErrorCodes.Crm.MergeSurvivorNotLinked] = Names.General,
        [DomainErrorCodes.Crm.MergeBlockedIntoActive] = Names.General,
        [DomainErrorCodes.Crm.ClientAlreadyMerged] = Names.General,
        [DomainErrorCodes.Crm.ImportPhoneExists] = Names.General,
        [DomainErrorCodes.Crm.ImportEmailExists] = Names.General,
        [DomainErrorCodes.Crm.ImportTooManyRows] = Names.General,
        [DomainErrorCodes.Crm.ImportRowNotCreated] = Names.General,

        // Attendance
        [DomainErrorCodes.Attendance.InvalidStateTransition] = Names.General,

        // Notification
        [DomainErrorCodes.Notification.ChannelNotConfigured] = Names.General,
        [DomainErrorCodes.Notification.DuplicateRequest] = Names.General,
        [DomainErrorCodes.Notification.RecipientNotResolved] = Names.General,
        [DomainErrorCodes.Notification.DeliveryFailed] = Names.General,
        [DomainErrorCodes.Notification.NotFound] = Names.General,
        [DomainErrorCodes.Notification.InvalidRecipientRef] = Names.General,
        [DomainErrorCodes.Notification.StudioLessRequiresActorRecipient] = Names.General,
        [DomainErrorCodes.Notification.PushNotAllowed] = Names.General,
        [DomainErrorCodes.Notification.RecipientHasNoAddress] = Names.General,
        [DomainErrorCodes.PushSubscription.EndpointInvalid] = Names.General,

        // Messenger
        [DomainErrorCodes.Messenger.PageNotConnected] = Names.General,
        [DomainErrorCodes.Messenger.OutsideMessagingWindow] = Names.General,
        [DomainErrorCodes.Messenger.TemplateNotApproved] = Names.General,
        [DomainErrorCodes.Messenger.RecipientUnreachable] = Names.General,

        // #8687 (AUD-NOTI-008) — Notifications keys thrown as literals. General on purpose: none of them is a form line (no
        // Notifications form draws field errors), and a wrong logical name would put the text under the wrong input.
        [DomainErrorCodes.Notification.PreferenceUpdateDenied] = Names.General,
        [DomainErrorCodes.Notification.QuietHoursEmptyWindow] = Names.General,
        [DomainErrorCodes.Notification.OperatorReasonRequired] = Names.General,
        [DomainErrorCodes.Notification.NotFailed] = Names.General,
        [DomainErrorCodes.Notification.RetryContentGone] = Names.General,
        [DomainErrorCodes.Notification.RetryPending] = Names.General,
        [DomainErrorCodes.Notification.QuietHoursUnknownPassThrough] = Names.General,
        [DomainErrorCodes.Notification.QuietHoursInvalidTimeZone] = Names.General,
        [DomainErrorCodes.Notification.TenantIdNotApplicableForStudioLessRequest] = Names.General,
        [DomainErrorCodes.Notification.EmailMailboxRejected] = Names.General,
        [DomainErrorCodes.Notification.EmailAddressInvalid] = Names.General,
        [DomainErrorCodes.Notification.EmailPlaintextRequired] = Names.General,
        [DomainErrorCodes.Notification.EmailReplyToInvalid] = Names.General,
        [DomainErrorCodes.Notification.HiddenBannerSlotRequired] = Names.General,
        [DomainErrorCodes.Notification.HiddenBannerAlarmEpisodeRequired] = Names.General,
        [DomainErrorCodes.ActionItem.RecipientRequired] = Names.General,
        [DomainErrorCodes.ActionItem.SubjectRequired] = Names.General,
        [DomainErrorCodes.ActionItem.DeadlineBeforeVisible] = Names.General,
        [DomainErrorCodes.ActionItem.SpaceRecipientTenantMismatch] = Names.General,
        [DomainErrorCodes.PushSubscription.ActorRequired] = Names.General,
        [DomainErrorCodes.PushSubscription.FieldTooLong] = Names.General,

        // Shop
        [DomainErrorCodes.Shop.ProductPriceInvalid] = Names.Price,
        [DomainErrorCodes.Shop.ProductStockInvalid] = Names.Stock,
        [DomainErrorCodes.Shop.ProductUnavailable] = Names.General,
        [DomainErrorCodes.Shop.ProductOutOfStock] = Names.General,
        [DomainErrorCodes.Shop.ProductNotFound] = Names.General,
        [DomainErrorCodes.Shop.OrderEmpty] = Names.General,
        [DomainErrorCodes.Shop.OrderNotFound] = Names.General,
        [DomainErrorCodes.Shop.OrderNotCancellable] = Names.General,
        [DomainErrorCodes.Shop.ConcurrentChange] = Names.General,
        [DomainErrorCodes.Shop.OrderQtyInvalid] = Names.Quantity,

        // Payment
        [DomainErrorCodes.Payment.AmountInvalid] = Names.Amount,
        [DomainErrorCodes.Payment.InvalidSignature] = Names.General,
        [DomainErrorCodes.Payment.OrderIdExists] = Names.General,
        [DomainErrorCodes.Payment.OrderAlreadySettled] = Names.General,
        [DomainErrorCodes.Payment.OrderNotFound] = Names.General,
        [DomainErrorCodes.Payment.OrderVoided] = Names.General,
        [DomainErrorCodes.Payment.OrderHasSettlements] = Names.General,
        [DomainErrorCodes.Payment.OrderLapsed] = Names.General,
        [DomainErrorCodes.Payment.OrderRefunded] = Names.General,
        [DomainErrorCodes.Payment.OrderAttemptExpired] = Names.General,
        [DomainErrorCodes.Payment.ReminderTooSoon] = Names.General,
        [DomainErrorCodes.Payment.ReminderRequesterRequired] = Names.General,
        [DomainErrorCodes.Payment.AmountExceedsOutstanding] = Names.Amount,
        [DomainErrorCodes.Payment.OrderAlreadyRecorded] = Names.General,
        [DomainErrorCodes.Payment.CheckoutStillOpen] = Names.General,
        [DomainErrorCodes.Payment.CashNotAccepted] = Names.General,
        [DomainErrorCodes.Payment.TerminalIntegratorNotConfigured] = Names.General,
        [DomainErrorCodes.Payment.PosProviderNotConnected] = Names.General,
        [DomainErrorCodes.Payment.MonobankTerminalCredentialInvalid] = Names.General,
        [DomainErrorCodes.Payment.MonobankTerminalTokenRejected] = Names.General,
        [DomainErrorCodes.Payment.MonobankTerminalVerificationUnavailable] = Names.General,
        [DomainErrorCodes.Payment.MonobankTerminalNoneRegistered] = Names.General,
        [DomainErrorCodes.Payment.MonobankTerminalMultipleRegistered] = Names.General,
        [DomainErrorCodes.Payment.TerminalChargeInProgress] = Names.General,
        [DomainErrorCodes.Payment.TerminalRefundRrnUnavailable] = Names.General,
        [DomainErrorCodes.Payment.NotFound] = Names.General,
        [DomainErrorCodes.Payment.InvalidTransition] = Names.General,
        [DomainErrorCodes.Payment.RefundRequiresCompleted] = Names.General,
        [DomainErrorCodes.Payment.RefundAmountInvalid] = Names.Amount,
        [DomainErrorCodes.Payment.RefundRequiresRefundOwed] = Names.General,
        [DomainErrorCodes.Payment.RefundAlreadyPending] = Names.General,
        [DomainErrorCodes.Payment.LiqPayPublicKeyMissing] = Names.General,
        [DomainErrorCodes.Payment.OrderNotOverSettled] = Names.General,
        [DomainErrorCodes.Payment.OrderNotFoundForRefund] = Names.General,
        [DomainErrorCodes.Payment.CreditRequiresLateSettlement] = Names.General,
        [DomainErrorCodes.Payment.CreditNeedsLiveBooking] = Names.General,
        [DomainErrorCodes.Payment.CreditSeatTaken] = Names.General,
        [DomainErrorCodes.Payment.CreditNotSupportedForSubject] = Names.General,
        [DomainErrorCodes.Payment.ActorNotPayee] = Names.General,
        [DomainErrorCodes.Payment.LiqPayNotConfigured] = Names.General,
        [DomainErrorCodes.Payment.LiqPayDemoCredential] = Names.General,
        [DomainErrorCodes.Payment.MonobankNotConfigured] = Names.General,
        [DomainErrorCodes.Payment.MonobankInvalidSignature] = Names.General,
        [DomainErrorCodes.Payment.MonobankInvoiceCreateFailed] = Names.General,
        [DomainErrorCodes.Payment.RefundProviderUnsupported] = Names.General,
        [DomainErrorCodes.Payment.RefundNotAcceptable] = Names.General,
        [DomainErrorCodes.Payment.RefundProviderDuplicate] = Names.General,
        [DomainErrorCodes.Payment.StoredMethodTokenRequired] = Names.General,
        [DomainErrorCodes.Payment.StoredMethodTokenHashRequired] = Names.General,
        [DomainErrorCodes.Payment.StoredMethodNotFound] = Names.General,
        [DomainErrorCodes.Payment.ConcurrentModification] = Names.General,
        [DomainErrorCodes.Payment.QueuedCallbackInvalidTransition] = Names.General,

        // Integration
        [DomainErrorCodes.Integration.GoogleCalendarEventInvalidRange] = Names.General,
        [DomainErrorCodes.Integration.GoogleCalendarRequestFailed] = Names.General,
        [DomainErrorCodes.Integration.GoogleOAuthTokenRequestFailed] = Names.General,

        // Membership
        [DomainErrorCodes.Membership.VisitsInvalid] = Names.Visits,
        [DomainErrorCodes.Membership.InvalidValidityPeriod] = Names.Validity,
        [DomainErrorCodes.Membership.VisitsExhausted] = Names.General,
        [DomainErrorCodes.Membership.Expired] = Names.General,
        [DomainErrorCodes.Membership.NotYetValid] = Names.General,
        [DomainErrorCodes.Membership.Frozen] = Names.General,
        [DomainErrorCodes.Membership.ExtensionNotLater] = Names.Validity,
        [DomainErrorCodes.Membership.NotFound] = Names.General,
        [DomainErrorCodes.Membership.DoesNotCoverIndividualSession] = Names.General,
        [DomainErrorCodes.Membership.DoesNotCoverClass] = Names.General,
        [DomainErrorCodes.Membership.PlanScopeInvalid] = Names.General,
        [DomainErrorCodes.Membership.PlanNotFound] = Names.General,
        [DomainErrorCodes.Membership.PlanNameInvalid] = Names.Name,
        [DomainErrorCodes.Membership.PlanVisitsInvalid] = Names.Visits,
        [DomainErrorCodes.Membership.PlanDurationInvalid] = Names.Validity,
        [DomainErrorCodes.Membership.PlanPriceInvalid] = Names.Price,
        [DomainErrorCodes.Membership.PlanPauseInvalid] = Names.Pause,
        [DomainErrorCodes.Membership.PlanFirstVisitStartInvalid] = Names.FirstVisitStart,
        [DomainErrorCodes.Membership.PlanGiftMonthsInvalid] = Names.GiftMonths,
        [DomainErrorCodes.Membership.PauseNotAllowed] = Names.General,
        [DomainErrorCodes.Membership.PlanNotAvailable] = Names.General,
        [DomainErrorCodes.Membership.PlanNotGiftable] = Names.General,
        [DomainErrorCodes.Membership.PurchaseIsGift] = Names.General,
        [DomainErrorCodes.Membership.PurchaseNotAGift] = Names.General,
        [DomainErrorCodes.Membership.PurchaseAlreadyCompleted] = Names.General,
        [DomainErrorCodes.Membership.PurchaseCancelled] = Names.General,

        // Practitioner
        [DomainErrorCodes.Practitioner.DisplayNameRequired] = Names.Name,
        [DomainErrorCodes.Practitioner.DisplayNameTooLong] = Names.Name,
        [DomainErrorCodes.Practitioner.DisplayNameLooksLikeEmail] = Names.Name,
        [DomainErrorCodes.Practitioner.ProfileNotFound] = Names.General,
        [DomainErrorCodes.Practitioner.ProfileNotInDraft] = Names.General,
        [DomainErrorCodes.Practitioner.ProfileNotActive] = Names.General,
        [DomainErrorCodes.Practitioner.ProfileCannotBeSuspended] = Names.General,
        [DomainErrorCodes.Practitioner.ProfileNotSuspended] = Names.General,
        [DomainErrorCodes.Practitioner.ProfileAlreadyDeleted] = Names.General,
        [DomainErrorCodes.Practitioner.ProfileDeleted] = Names.General,
        [DomainErrorCodes.Practitioner.ReasonCodeRequired] = Names.Reason,
        [DomainErrorCodes.Practitioner.AtLeastOneDisciplineRequired] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.DisciplineAlreadyAdded] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.DisciplineNotFound] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.CannotRemoveLastDisciplineWhileActive] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.TooManyDisciplines] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.SlugRequired] = Names.Slug,
        [DomainErrorCodes.Practitioner.SlugLengthInvalid] = Names.Slug,
        [DomainErrorCodes.Practitioner.SlugFormatInvalid] = Names.Slug,
        [DomainErrorCodes.Practitioner.SlugLooksLikePhone] = Names.Slug,
        [DomainErrorCodes.Practitioner.SlugReserved] = Names.Slug,
        [DomainErrorCodes.Practitioner.SlugAlreadyTaken] = Names.Slug,
        [DomainErrorCodes.Practitioner.SocialLinkInvalid] = Names.Link,
        [DomainErrorCodes.Practitioner.PracticeSinceInFuture] = Names.PracticeSince,
        [DomainErrorCodes.Practitioner.PracticeSinceTooEarly] = Names.PracticeSince,
        [DomainErrorCodes.Practitioner.PracticeSinceInvalid] = Names.PracticeSince,
        [DomainErrorCodes.Practitioner.TooManyMainDisciplines] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.DisciplineSinceYearInFuture] = Names.DisciplineSinceYear,
        [DomainErrorCodes.Practitioner.DisciplineSinceYearTooEarly] = Names.DisciplineSinceYear,
        [DomainErrorCodes.Practitioner.DisciplineCredentialTooLong] = Names.DisciplineCredential,
        [DomainErrorCodes.Practitioner.OwnDisciplineNameInvalid] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.TooManyOwnDisciplines] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.OwnDisciplineIsSystem] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.OwnDisciplineDirectionUnknown] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.DisciplineNotOwn] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.TakedownReasonRequired] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.AudienceNotYetAvailable] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.AudienceUnknown] = Names.Disciplines,
        [DomainErrorCodes.Practitioner.InvalidCancellationWindow] = Names.CancellationWindow,

        // Student
        [DomainErrorCodes.Student.DisplayNameRequired] = Names.Name,
        [DomainErrorCodes.Student.DisplayNameTooLong] = Names.Name,
        [DomainErrorCodes.Student.DisplayNameLooksLikeEmail] = Names.Name,
        [DomainErrorCodes.Student.ProfileNotFound] = Names.General,
        [DomainErrorCodes.Student.TooManyDisciplines] = Names.Disciplines,
        [DomainErrorCodes.Student.TeacherContactPhoneInvalid] = Names.Phone,
        [DomainErrorCodes.Student.TeacherContactEmailInvalid] = Names.Email,
        [DomainErrorCodes.Student.TeacherContactKindInvalid] = Names.Contact,

        // Relationships
        [DomainErrorCodes.Relationships.FollowBlocked] = Names.General,
        [DomainErrorCodes.Relationships.SelfRequestForbidden] = Names.General,
        [DomainErrorCodes.Relationships.WindowAlreadyPast] = Names.Time,
        [DomainErrorCodes.Relationships.InterestRequestNotOpen] = Names.General,
        [DomainErrorCodes.Relationships.InterestRequestNotYetExpirable] = Names.General,
        [DomainErrorCodes.Relationships.InterestNoteTooLong] = Names.Note,
        [DomainErrorCodes.Relationships.InterestDisciplineUnknown] = Names.General,
        [DomainErrorCodes.Relationships.SeekWhenRequired] = Names.Time,
        [DomainErrorCodes.Relationships.SeekWhenAmbiguous] = Names.Time,
        [DomainErrorCodes.Relationships.SeekCityUnknown] = Names.General,
        [DomainErrorCodes.Relationships.SeekDistrictNotInCity] = Names.General,
        [DomainErrorCodes.Relationships.InterestRequestNotRenewable] = Names.General,
        [DomainErrorCodes.Relationships.InterestRequestNotAddressed] = Names.General,
        [DomainErrorCodes.Relationships.SeekRequestLimit] = Names.General,
        [DomainErrorCodes.Relationships.TeacherSeekNotFound] = Names.General,
        [DomainErrorCodes.Relationships.TeacherSeekForbidden] = Names.General,
        [DomainErrorCodes.Relationships.TeacherSeekNotOpen] = Names.General,
        [DomainErrorCodes.Relationships.TeacherSeekNotYetExpirable] = Names.General,
        [DomainErrorCodes.Relationships.TeacherSeekAlreadyOpen] = Names.General,
        [DomainErrorCodes.Relationships.TeacherSeekAlreadyAnswered] = Names.General,
        [DomainErrorCodes.Relationships.TeacherSeekArrangementUnknown] = Names.General,
        [DomainErrorCodes.Relationships.TeacherSeekDemandCountInvalid] = Names.General,
        [DomainErrorCodes.Relationships.InterestRequestNotAcknowledged] = Names.General,
        [DomainErrorCodes.Relationships.InterestRequestAlreadyLinked] = Names.General,
        [DomainErrorCodes.Relationships.LinkedSessionRequired] = Names.General,
        [DomainErrorCodes.Relationships.DuplicateInterestRequest] = Names.General,
        [DomainErrorCodes.Relationships.TooManyOpenRequests] = Names.General,
        [DomainErrorCodes.Relationships.InterestRequestUnavailable] = Names.General,
        [DomainErrorCodes.Relationships.InterestRequestNotFound] = Names.General,
        [DomainErrorCodes.Relationships.InviteeNameRequired] = Names.Name,
        [DomainErrorCodes.Relationships.InviteeNameTooLong] = Names.Name,
        [DomainErrorCodes.Relationships.InviteeContactRequired] = Names.Contact,
        [DomainErrorCodes.Relationships.InviteeContactInvalid] = Names.Contact,
        [DomainErrorCodes.Relationships.InvitationNotFound] = Names.General,
        [DomainErrorCodes.Relationships.InvitationExpired] = Names.General,
        [DomainErrorCodes.Relationships.InvitationRevoked] = Names.General,
        [DomainErrorCodes.Relationships.InvitationAlreadyAccepted] = Names.General,
        [DomainErrorCodes.Relationships.SelfEdgeForbidden] = Names.General,
        [DomainErrorCodes.Relationships.InvitationRateLimited] = Names.General,
        [DomainErrorCodes.Relationships.SelfRecommendationForbidden] = Names.General,
        [DomainErrorCodes.Relationships.RecommendationNoteTooLong] = Names.Note,
        [DomainErrorCodes.Relationships.RecommendationNotOpen] = Names.General,
        [DomainErrorCodes.Relationships.RecommendationNotYetExpirable] = Names.General,
        [DomainErrorCodes.Relationships.RecommendationUnavailable] = Names.General,
        [DomainErrorCodes.Relationships.DuplicateRecommendation] = Names.General,
        [DomainErrorCodes.Relationships.TooManyOpenRecommendations] = Names.General,
        [DomainErrorCodes.Relationships.AlreadyCollaborating] = Names.General,
        [DomainErrorCodes.Relationships.RecommendationNotFound] = Names.General,
        [DomainErrorCodes.Relationships.ContactAskSelfForbidden] = Names.General,
        [DomainErrorCodes.Relationships.ContactAskReasonTooLong] = Names.Note,
        [DomainErrorCodes.Relationships.ContactAskNotOpen] = Names.General,
        [DomainErrorCodes.Relationships.ContactOfferNotPending] = Names.General,
        [DomainErrorCodes.Relationships.ContactAskChannelRequired] = Names.General,
        [DomainErrorCodes.Relationships.ContactAskCooldown] = Names.General,
        [DomainErrorCodes.Relationships.ContactAskerInvalid] = Names.General,
        [DomainErrorCodes.Relationships.ContactAskAlreadyOpen] = Names.General,
        [DomainErrorCodes.Relationships.ContactAlreadyShared] = Names.General,
        [DomainErrorCodes.Relationships.ContactAskNotFound] = Names.General,
        [DomainErrorCodes.Relationships.NoClientRelationship] = Names.General,
        [DomainErrorCodes.Relationships.EdgeNotFound] = Names.General,
        [DomainErrorCodes.Relationships.CannotBlockSelf] = Names.General,

        // People
        [DomainErrorCodes.People.ActionNotAvailable] = Names.General,

        // Media
        [DomainErrorCodes.Media.UploadEmpty] = Names.File,
        [DomainErrorCodes.Media.UploadTooLarge] = Names.File,
        [DomainErrorCodes.Media.ContentTypeNotAllowed] = Names.File,

        // Trust
        [DomainErrorCodes.Trust.LedgerAlreadyExists] = Names.General,
        [DomainErrorCodes.Trust.LedgerNotFound] = Names.General,
        [DomainErrorCodes.Trust.SignallerMustBeParticipant] = Names.General,
        [DomainErrorCodes.Trust.SharedActRequiresTwoParticipants] = Names.General,
        [DomainErrorCodes.Trust.MultiplierNotNeutral] = Names.General,
        [DomainErrorCodes.Trust.WeightNotConfiguredForAct] = Names.General,
        [DomainErrorCodes.Trust.SubjectMustBeOpaque] = Names.General,

        // StudioCollaboration
        [DomainErrorCodes.StudioCollaboration.NotInvited] = Names.General,
        [DomainErrorCodes.StudioCollaboration.NotActive] = Names.General,
        [DomainErrorCodes.StudioCollaboration.NotPaused] = Names.General,
        [DomainErrorCodes.StudioCollaboration.AlreadyTerminal] = Names.General,
        [DomainErrorCodes.StudioCollaboration.ReasonCodeRequired] = Names.Reason,
        [DomainErrorCodes.StudioCollaboration.PorukaAlreadyGranted] = Names.General,
        [DomainErrorCodes.StudioCollaboration.NotAParty] = Names.General,
        [DomainErrorCodes.StudioCollaboration.NotTheAddressee] = Names.General,
        [DomainErrorCodes.StudioCollaboration.NotTheInitiator] = Names.General,
        [DomainErrorCodes.StudioCollaboration.NotTheStudio] = Names.General,
        [DomainErrorCodes.StudioCollaboration.NotThePausingParty] = Names.General,
        [DomainErrorCodes.StudioCollaboration.CannotBeOwnStudio] = Names.General,
        // #7438 — ending is refused while the teacher still leads future classes; a state refusal, said on the sheet and not under a field.
        [DomainErrorCodes.StudioCollaboration.EndHasFutureClasses] = Names.General,

        // Legal
        [DomainErrorCodes.Legal.NotFound] = Names.General,
        [DomainErrorCodes.Legal.DraftAlreadyExists] = Names.General,
        [DomainErrorCodes.Legal.DocumentIsPublished] = Names.General,
        [DomainErrorCodes.Legal.InvalidStatusTransition] = Names.General,
        [DomainErrorCodes.Legal.TranslationRequired] = Names.Translation,
        [DomainErrorCodes.Legal.LocaleMissing] = Names.Translation,
        [DomainErrorCodes.Legal.EffectiveDateInFuture] = Names.EffectiveDate,
        [DomainErrorCodes.Legal.EffectiveDateTooSoon] = Names.EffectiveDate,
        [DomainErrorCodes.Legal.ActivationNotDue] = Names.General,
        [DomainErrorCodes.Legal.LocaleInvalid] = Names.General,
        [DomainErrorCodes.Legal.ReasonRequired] = Names.General,
        [DomainErrorCodes.Legal.VersionInvalid] = Names.General,
        [DomainErrorCodes.Legal.AnnouncementPending] = Names.General,
        [DomainErrorCodes.Legal.TitleRequired] = Names.Title,
        [DomainErrorCodes.Legal.BodyTooLong] = Names.Body,
        [DomainErrorCodes.Legal.ChangeSummaryTooLong] = Names.ChangeSummary,
        [DomainErrorCodes.Legal.ChangeSummaryRequired] = Names.ChangeSummary,
        [DomainErrorCodes.Legal.ConcurrentPublish] = Names.General,
        [DomainErrorCodes.Legal.ConcurrentChange] = Names.General,
        [DomainErrorCodes.Legal.TranslationConflict] = Names.General,

        // Subscription
        [DomainErrorCodes.Subscription.PlanNotPurchasable] = Names.General,
        [DomainErrorCodes.Subscription.AlreadyExists] = Names.General,
        [DomainErrorCodes.Subscription.ProviderNotConfigured] = Names.General,
        [DomainErrorCodes.Subscription.CancellationAlreadyScheduled] = Names.General,
        [DomainErrorCodes.Subscription.TermsNotPublished] = Names.General,
        [DomainErrorCodes.Subscription.TrialUnavailable] = Names.General,
        [DomainErrorCodes.Subscription.TermsChanged] = Names.General,
        [DomainErrorCodes.Subscription.NotFound] = Names.General,

        // Enrollment
        [DomainErrorCodes.Enrollment.NotActive] = Names.General,
        [DomainErrorCodes.Enrollment.StepNotInPath] = Names.General,
        [DomainErrorCodes.Enrollment.NotFound] = Names.General,
        [DomainErrorCodes.Enrollment.PathNotPublished] = Names.General,
        [DomainErrorCodes.Enrollment.AlreadyEnrolled] = Names.General,
        [DomainErrorCodes.Enrollment.SubjectKindMismatch] = Names.General,
        [DomainErrorCodes.Enrollment.CannotEnrolInOwnPlan] = Names.General,
        [DomainErrorCodes.Enrollment.NoOpenTeacherEdge] = Names.General,

        // LearningPath
        [DomainErrorCodes.LearningPath.StepContentOutOfScope] = Names.General,

        // Platform
        [DomainErrorCodes.Platform.ProRequired] = Names.General,
        // #7340 — a plan limit is a state refusal about the whole action («you have reached the limit»), not about one input.
        [DomainErrorCodes.Platform.QuotaExceededRentableHalls] = Names.General,
        [DomainErrorCodes.Platform.QuotaExceededOnlineClasses] = Names.General,
        [DomainErrorCodes.Platform.QuotaExceededOnlinePayments] = Names.General,
        [DomainErrorCodes.Platform.QuotaExceededPrepayClass] = Names.General,
        [DomainErrorCodes.Platform.QuotaExceededShopProducts] = Names.General,
        [DomainErrorCodes.Platform.QuotaExceededWidgetSites] = Names.General,
    };
}
