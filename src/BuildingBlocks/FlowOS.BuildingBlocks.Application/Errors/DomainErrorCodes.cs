// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Errors;

/// <summary>
/// Canonical dot-namespaced domain error codes raised by InvalidOperationException.
/// </summary>
public static class DomainErrorCodes
{
    public static class DeveloperPlatform
    {
        public const string WebhookUrlInvalid = "developer_platform.webhook_url_invalid";
        public const string DeliveryFinished = "developer_platform.delivery_finished";
        public const string WebhookKeyMissing = "developer_platform.webhook_key_missing";
        public const string AppPrivate = "developer_platform.app_private";
        public const string ConsentInvalid = "developer_platform.consent_invalid";
        public const string InstallationRevoked = "developer_platform.installation_revoked";
        public const string ReviewRequired = "developer_platform.review_required";
        public const string AppNameInvalid = "developer_platform.app_name_invalid";
        public const string AppNotOwned = "developer_platform.app_not_owned";
        public const string ScopesInvalid = "developer_platform.scopes_invalid";
        public const string VersionPending = "developer_platform.version_pending";
        public const string VersionNotFound = "developer_platform.version_not_found";
        public const string VersionNotPending = "developer_platform.version_not_pending";
        public const string VersionNotPublished = "developer_platform.version_not_published";
        public const string RejectionReasonInvalid = "developer_platform.rejection_reason_invalid";
        public const string DisplayNameInvalid = "developer_platform.display_name_invalid";
        public const string AccountSuspended = "developer_platform.account_suspended";
        public const string SuspensionKindInvalid = "developer_platform.suspension_kind_invalid";
        public const string SuspensionReasonInvalid = "developer_platform.suspension_reason_invalid";
        public const string OperatorReasonInvalid = "developer_platform.operator_reason_invalid";
        public const string ReinstatementNeedsOperator = "developer_platform.reinstatement_needs_operator";
        public const string ReinstatementNeedsDeveloper = "developer_platform.reinstatement_needs_developer";
        public const string RedirectUriInvalid = "developer_platform.redirect_uri_invalid";
        public const string GrantInvalid = "developer_platform.grant_invalid";
        public const string ClientSecretLimit = "developer_platform.client_secret_limit";
        public const string ClientSecretNotFound = "developer_platform.client_secret_not_found";
        public const string AppHeld = "developer_platform.app_held";
        public const string ReportNotAParty = "developer_platform.report_not_a_party";
        public const string ReportCategoryInvalid = "developer_platform.report_category_invalid";
        public const string ReportDescriptionInvalid = "developer_platform.report_description_invalid";
        public const string ResponseInvalid = "developer_platform.response_invalid";
        public const string ReviewerInvalid = "developer_platform.reviewer_invalid";
        public const string DecisionInvalid = "developer_platform.decision_invalid";
        public const string ReportNotFound = "developer_platform.report_not_found";
        public const string ReportAlreadyDecided = "developer_platform.report_already_decided";
        public const string AccountNotFound = "developer_platform.account_not_found";
        public const string DecisionNoteInvalid = "developer_platform.decision_note_invalid";
        public const string DeveloperResponseMissing = "developer_platform.developer_response_missing";
        public const string StudioAppNotFound = "developer_platform.studio_app_not_found";
        public const string SpaceManagerRequired = "developer_platform.space_manager_required";
    }

    public static class Tenant
    {
        public const string Suspended = "tenant.suspended";
        public const string ContextRequired = "tenant.context_required";
        public const string SlugNotFound = "tenant.slug_not_found";
        public const string InvalidTelephone = "tenant.invalid_telephone";
        public const string BookingNotOpen = "tenant.booking_not_open";
        public const string LogoRefRequired = "tenant.logo_ref_required";
        public const string InvalidBillingContactEmail = "tenant.invalid_billing_contact_email";

        // #5499 — the studio settings editor already refuses per row using the same value object, so this
        // is the backstop for a write that reached the handler another way, same posture as the
        // practitioner-side SocialLinkInvalid above.
        public const string SocialLinkInvalid = "tenant.social_link_invalid";

        // #5501 — same shape as the Practitioner.Gallery* codes below, mirrored onto Tenant.Gallery.
        public const string GalleryItemInvalid = "tenant.gallery_item_invalid";
        public const string GalleryFull = "tenant.gallery_full";
        public const string ReasonRequired = "tenant.reason_required";
        public const string GalleryItemExists = "tenant.gallery_item_exists";
        public const string GalleryItemNotFound = "tenant.gallery_item_not_found";

        // #5621 — the studio's booking-cancellation deadline. Negative refused; zero is legitimate.
        public const string InvalidCancellationWindow = "tenant.invalid_cancellation_window";

        // D52-X90 / #7677 — the hours before a class at which a space is warned of low attendance: only 3, 6, 12 or 24.
        public const string InvalidLowAttendanceHours = "tenant.invalid_low_attendance_hours";
    }

    public static class Place
    {
        // #2715 — the code existed and had no words. A studio's welcomed-disciplines list holds a name the
        // taxonomy no longer knows (valid when it was saved, since retired), and the body re-sends the whole
        // set on every toggle — so the next chip tapped raised this, and nothing caught it. Now something
        // does; this is what it says.
        public const string DisciplineUnknown = "place.discipline_unknown";

        // #7664 / D48 — amenities of a place.
        public const string AmenityUnknown = "place.amenity_unknown";
        // #10444 / D19-S3 — the line under the name of a space.
        public const string UnderNameLimit = "place.under_name_limit";
        public const string UnderNameDuplicate = "place.under_name_duplicate";
        public const string UnderNameKeyUnknown = "place.under_name_key_unknown";
        public const string AmenityDuplicate = "place.amenity_duplicate";
        public const string AmenityKeyInvalid = "place.amenity_key_invalid";
        public const string AmenityDetailMismatch = "place.amenity_detail_mismatch";
        public const string AmenityDetailAmbiguous = "place.amenity_detail_ambiguous";
        public const string AmenityHoursInvalid = "place.amenity_hours_invalid";
        public const string AmenityFloorInvalid = "place.amenity_floor_invalid";
        public const string AmenityShelterMinutesInvalid = "place.amenity_shelter_minutes_invalid";
        public const string AmenityShelterIncomplete = "place.amenity_shelter_incomplete";
        public const string AmenityShelterTransferInvalid = "place.amenity_shelter_transfer_invalid";
        public const string AmenityShelterOutcomeInvalid = "place.amenity_shelter_outcome_invalid";
        public const string AmenityTextInvalid = "place.amenity_text_invalid";
        public const string AmenityChoiceUnknown = "place.amenity_choice_unknown";
        public const string OwnAmenityTextRequired = "place.own_amenity_text_required";
        public const string OwnAmenityTextTooLong = "place.own_amenity_text_too_long";
        public const string OwnAmenitiesLimit = "place.own_amenities_limit";
        public const string OwnAmenityDuplicate = "place.own_amenity_duplicate";
        public const string OwnAmenityGroupUnknown = "place.own_amenity_group_unknown";

        // #7344 / D16-S3 — «Поруч» of a place.
        public const string NearbyKindInvalid = "place.nearby_kind_invalid";
        public const string NearbyDuplicate = "place.nearby_duplicate";
        public const string NearbyDistanceRequired = "place.nearby_distance_required";
        public const string NearbyDistanceAmbiguous = "place.nearby_distance_ambiguous";
        public const string NearbyMetresInvalid = "place.nearby_metres_invalid";
        public const string NearbyPlaceInvalid = "place.nearby_place_invalid";

        // #10379 / DEC-409 — the outage queue of a place.
        public const string PowerOutageQueueInvalid = "place.power_outage_queue_invalid";
    }

    public static class Schedule
    {
        public const string SlotInvalidTimeRange = "schedule.slot_invalid_time_range";
        public const string SlotStartInPast = "schedule.slot_start_in_past";
        public const string CapacityInvalid = "schedule.capacity_invalid";
        public const string ClassCancelled = "schedule.class_cancelled";
        // DEC-236 item 3 (#7384) — moving a class online is not a general format change.
        public const string ClassAlreadyOnline = "schedule.class_already_online";
        // DEC-362 B-5 (#7904) — placing a practitioner's draft in a studio's hall.
        public const string NoLeaseForHall = "schedule.no_lease_for_hall";
        // #6978 / DEC-163 — online classes (a room link instead of a hall).
        public const string OnlineLinkRequired = "schedule.online_link_required";
        public const string MeetingLinkRequiresOnline = "schedule.meeting_link_requires_online";
        public const string OnlineClassHasNoVenue = "schedule.online_class_has_no_venue";
        public const string HybridClassRequiresPlace = "schedule.hybrid_class_requires_place";
        // #8950 / INV-SCH-020 — an in-person class with no studio names its place.
        public const string PlaceRequired = "schedule.place_required";
        public const string SlotHasAVenue = "schedule.slot_has_a_venue";
        public const string AlarmRequiresPlace = "schedule.alarm_requires_place";
        // #7309 / DEC-182 — pausing a class by hand.
        public const string SlotAlreadyPaused = "schedule.slot_already_paused";
        public const string SlotNotOpenForPause = "schedule.slot_not_open_for_pause";
        public const string SlotNotOpenable = "schedule.slot_not_openable";
        public const string SlotNotPaused = "schedule.slot_not_paused";
        public const string ResumeTimeInPast = "schedule.resume_time_in_past";
        // #7347 / DEC-229 — an alarm holding a class.
        public const string SlotNotOpenForAlarm = "schedule.slot_not_open_for_alarm";
        public const string SlotNotInAlarm = "schedule.slot_not_in_alarm";
        public const string FormatLocked = "schedule.format_locked";
        public const string SlotAlreadyEnded = "schedule.slot_already_ended";
        public const string SlotAlreadyStarted = "schedule.slot_already_started";
        public const string MeetingLinkInvalid = "schedule.meeting_link_invalid";
        public const string MeetingLinkTooLong = "schedule.meeting_link_too_long";
        public const string SlotNotFound = "schedule.slot_not_found";
        public const string SlotNotOpenForClaim = "schedule.slot_not_open_for_claim";
        public const string SlotAlreadyClaimed = "schedule.slot_already_claimed";
        public const string SlotCapacityExceedsHall = "schedule.slot_capacity_exceeds_hall";
        public const string CapacityBelowBooked = "scheduling.capacity_below_booked";
        public const string ConfidentialRequiresLeaderOwned = "schedule.confidential_requires_leader_owned";
        public const string ConfidentialLocked = "schedule.confidential_locked";
        public const string PriceNegative = "schedule.price_negative";
        public const string DisciplineRequired = "schedule.discipline_required";
        public const string AudienceUnknown = "schedule.audience_unknown";
        public const string AudienceNotYetAvailable = "schedule.audience_not_yet_available";
        public const string DisciplineNotOwn = "schedule.discipline_not_own";
        public const string RecurrenceFrequencyInvalid = "schedule.recurrence_frequency_invalid";
        public const string RecurrenceEndRequired = "schedule.recurrence_end_required";
        public const string RecurrenceCountInvalid = "schedule.recurrence_count_invalid";
        public const string RecurrenceCountExceedsMax = "schedule.recurrence_count_exceeds_max";
        public const string RecurrenceUntilBeforeStart = "schedule.recurrence_until_before_start";
        public const string RecurrenceDatesRequired = "schedule.recurrence_dates_required";
        public const string RecurrenceDatesDuplicate = "schedule.recurrence_dates_duplicate";
        public const string HallUnavailable = "schedule.hall_unavailable";
        public const string WindowRented = "schedule.window_rented";
        public const string InstructorUnavailable = "schedule.instructor_unavailable";
        // #4480 — distinct from InstructorUnavailable above (double-booking against another ScheduleSlot):
        // this fires when the practitioner's own Unavailable calendar range (#4479's PractitionerAvailability)
        // overlaps, a different data source entirely. The message never says which — see PractitionerAvailabilityGuard.
        public const string PractitionerCalendarUnavailable = "schedule.practitioner_calendar_unavailable";

        // #4338 — the paste/CSV schedule import. These are PARSE rejections of one input line, not
        // aggregate invariants, but they reach a person through the same review surface as a domain
        // rejection does, so they carry the same dot-namespaced shape and the same localizer entries:
        // without one, DomainErrorLocalizer.Localize renders «Error: schedule.import.…» at the host.
        public const string ImportRowTooFewColumns = "schedule.import.row_too_few_columns";
        public const string ImportTitleRequired = "schedule.import.title_required";
        public const string ImportDateUnparseable = "schedule.import.date_unparseable";
        public const string ImportStartTimeUnparseable = "schedule.import.start_time_unparseable";
        public const string ImportEndTimeUnparseable = "schedule.import.end_time_unparseable";
        public const string ImportTimeRangeInvalid = "schedule.import.time_range_invalid";
        public const string ImportCapacityInvalid = "schedule.import.capacity_invalid";
        public const string ImportDisciplineRequired = "schedule.import.discipline_required";
        public const string ImportDisciplineUnknown = "schedule.import.discipline_unknown";
        public const string ImportPriceUnparseable = "schedule.import.price_unparseable";
        // A row that failed to be CREATED for a reason the domain did not name (a storage failure,
        // e.g.). The row is reported, not the batch — see ConfirmScheduleImportHandler.
        public const string ImportRowNotCreated = "schedule.import.row_not_created";
        // DEC-251 / DEC-254 (#7430) — a leader named in a row who is not among the space's teachers and instructors: the import stops at the row, with the name
        // carried so the host can add the instructor, pick one from the list, or skip the row.
        public const string ImportLeaderUnknown = "schedule.import.leader_unknown";
        // D21-I3 (#7430) — the first line of a paste that looks like column titles is not data, but the heuristic can be wrong, so it is a skipped row with this reason, not a vanished one.
        public const string ImportRowIsHeader = "schedule.import.row_is_header";

        // Google v2 G1 (#10255) — a Google Calendar / iCalendar (.ics) export read as a schedule source.
        public const string IcsNotACalendar = "schedule.import.ics_not_a_calendar";
        public const string IcsEventUnreadable = "schedule.import.ics_event_unreadable";
        public const string IcsAllDayEvent = "schedule.import.ics_all_day_event";
        public const string IcsTimeZoneUnknown = "schedule.import.ics_time_zone_unknown";
        public const string IcsRecurrenceUnsupported = "schedule.import.ics_recurrence_unsupported";
        public const string IcsTooManyOccurrences = "schedule.import.ics_too_many_occurrences";
    }

    public static class HostLease
    {
        public const string WindowInPast = "host_lease.window_in_past";
        public const string WindowTooFar = "host_lease.window_too_far";
    }

    // #7337 / DEC-228 item 1 — the refusals of a teacher's request for a window of a hall that a person can meet. The
    // programmer errors of the aggregate (an empty requester or hall, a negative price, a blank reason) are not here: nothing
    // a user does reaches them.
    public static class HallRental
    {
        public const string HallNotRentable = "hall_rental.hall_not_rentable";
        public const string WindowOutsideRentableHours = "hall_rental.window_outside_rentable_hours";
        public const string WindowTaken = "hall_rental.window_taken";
        public const string OwnHall = "hall_rental.own_hall";
        public const string WindowInPast = "hall_rental.window_in_past";
        public const string InvalidWindow = "hall_rental.invalid_window";
        public const string WindowNotOnStep = "hall_rental.window_not_on_step";
        public const string WindowBelowMinimum = "hall_rental.window_below_minimum";
        public const string NotFound = "hall_rental.not_found";
        public const string NotPending = "hall_rental.not_pending";
        public const string AlreadyTerminal = "hall_rental.already_terminal";
        public const string WindowStarted = "hall_rental.window_started";
        public const string NotTheRequester = "hall_rental.not_the_requester";
        public const string LandlordCannotMoveOnline = "hall_rental.landlord_cannot_move_online";
    }

    // #12320 / D52-X63b — the refusals of a teacher's «Шукаю зал» request a person can meet. The programmer errors of the aggregate are
    // not here: nothing a user does reaches them — same convention as HallRental above.
    public static class HallSeek
    {
        public const string WhenRequired = "hall_seek.when_required";
        public const string WhenAmbiguous = "hall_seek.when_ambiguous";
        public const string CityRequired = "hall_seek.city_required";
        public const string DurationInvalid = "hall_seek.duration_invalid";
        public const string ArrangementUnknown = "hall_seek.arrangement_unknown";
        public const string PriceInvalid = "hall_seek.price_invalid";
        public const string PeopleInvalid = "hall_seek.people_invalid";
        public const string NeedsInvalid = "hall_seek.needs_invalid";
        public const string DisciplineInvalid = "hall_seek.discipline_invalid";
        public const string AlreadyOpen = "hall_seek.already_open";
        public const string NotOpen = "hall_seek.not_open";
        public const string NotYetExpirable = "hall_seek.not_yet_expirable";
        public const string NotBooked = "hall_seek.not_booked";
    }

    // #12320 / D52-X63b — the refusals of a host's «Запропонувати зал» a person can meet; the aggregate's programmer errors are not here.
    public static class HallSeekOffer
    {
        public const string AlreadyOffered = "hall_seek_offer.already_offered";
        public const string DaysNotAsked = "hall_seek_offer.days_not_asked";
        public const string UntilBeforeFirst = "hall_seek_offer.until_before_first";
        public const string OccurrencesInvalid = "hall_seek_offer.occurrences_invalid";
        public const string CityMismatch = "hall_seek_offer.city_mismatch";
        public const string HallDoesNotFit = "hall_seek_offer.hall_does_not_fit";
        public const string NotOffered = "hall_seek_offer.not_offered";
        public const string PriceRaised = "hall_seek_offer.price_raised";
        public const string WindowTaken = "hall_seek_offer.window_taken";
    }

    // #7422 / DEC-249 D21-K1 — the refusals of a teacher's request to run a class in a foreign studio that a user
    // can meet. The programmer errors of the aggregate (an empty requester, a blank reason, an invalid party) are
    // not here: nothing a user does reaches them — same convention as HallRental above.
    public static class SlotHosting
    {
        public const string NotFound = "slot_hosting.not_found";
        public const string NotPending = "slot_hosting.not_pending";
        public const string WindowInPast = "slot_hosting.window_in_past";
        public const string NotTheRequester = "slot_hosting.not_the_requester";
        // #7431 S6b — the studio asked is no longer one she may ask (its collaboration with her ended while she filled the wizard): refused at send, before anything is made.
        public const string StudioNotAskable = "slot_hosting.studio_not_askable";
    }

    // #7981 / DEC-284 D28-E1 — the refusals of the host's evening window «Від – До». The rest of RentalTerms' errors are
    // programmer errors that a form cannot reach.
    public static class RentalTerms
    {
        public const string EveningWindowInvalid = "rental_terms.evening_window_invalid";
        public const string MinimumInvalid = "rental_terms.minimum_invalid";
        public const string EveningOutsideRentalHours = "rental_terms.evening_outside_rental_hours";
        public const string ConfirmationInvalid = "rental_terms.confirmation_invalid";
    }

    // #7361 — «Знайти зал»: the search of a teacher across studios. A request the form could not build, or a searcher with no practitioner profile.
    public static class HallSearch
    {
        public const string DurationInvalid = "hall_search.duration_invalid";
        public const string RadiusInvalid = "hall_search.radius_invalid";
        public const string DateOutOfRange = "hall_search.date_out_of_range";
        public const string PractitionerRequired = "hall_search.practitioner_required";
    }

    // #11190 — the trial price is for an ordinary group class only.
    public static class Trial
    {
        public const string NotEligibleForEventType = "trial.not_eligible_for_event_type";
    }

    public static class Booking
    {
        public const string ClassIsFull = "booking.class_is_full";
        public const string ConsentVersionInvalid = "booking.consent_version_invalid";
        public const string ConsentChannelInvalid = "booking.consent_channel_invalid";
        public const string ConsentAlreadyRecorded = "booking.consent_already_recorded";
        public const string DuplicateActiveBooking = "booking.duplicate_active_booking";
        public const string InvalidTransition = "booking.invalid_transition";
        public const string CancellationWindowExpired = "booking.cancellation_window_expired";
        // DEC-236 item 5 (#7385) — leaving a class that was moved online.
        public const string ClassNotMovedOnline = "booking.class_not_moved_online";
        public const string BookedAfterClassMovedOnline = "booking.booked_after_class_moved_online";
        public const string ClassLeaderNotReplaced = "booking.class_leader_not_replaced";
        public const string BookedAfterLeaderReplaced = "booking.booked_after_leader_replaced";
        public const string NotFound = "booking.not_found";
        public const string StudentNoteTooLong = "booking.student_note_too_long";
        public const string StudentNoteNotAllowed = "booking.student_note_not_allowed";
        public const string CancellationReasonRequired = "booking.cancellation_reason_required";

        // #6311 — a venue-less booking is cancelled by the owner of its slot, and only by them.
        public const string NotVenueless = "booking.not_venueless";
        public const string SlotNotFound = "booking.slot_not_found";
        public const string ConfidentialClassHasNoClient = "booking.confidential_class_has_no_client";
        public const string CancelNotSlotOwner = "booking.cancel_not_slot_owner";
        public const string DuplicateWaitlistEntry = "booking.duplicate_waitlist_entry";
        public const string SlotNotAtCapacity = "booking.slot_not_at_capacity";
        // #6767 — an individual session has one seat and no queue: the practitioner chooses who gets it.
        public const string WaitlistNotOfferedForIndividual = "booking.waitlist_not_offered_for_individual";
        public const string WaitlistEntryNotFound = "booking.waitlist_entry_not_found";
        public const string InvalidWaitlistTransition = "booking.invalid_waitlist_transition";
    }

    // DEC-295 item 1 (#7538) — the last way to sign in is not removed. The same literal as SignInWays.LastWayKey (the domain cannot reference this file); a test holds them equal.
    public static class SignIn
    {
        public const string LastWay = "sign_in.last_way";

        // DEC-432 / D52-X63j (#12166) — the way the account was born with (its key) is not removed. The same literal as SignInWays.PrimaryWayKey.
        public const string PrimaryWay = "sign_in.primary_way";
    }

    // D52-E10 (#9904) — the leader of a class in a space they do not host adds a person to it. Each is a reason shown to the leader, never nothing.
    public static class LeaderAdd
    {
        public const string NotLeader = "leader_add.not_leader";
        public const string ClassStarted = "leader_add.class_started";
        public const string ClassCancelled = "leader_add.class_cancelled";
        public const string StudentNotInList = "leader_add.student_not_in_list";
        public const string NameRequired = "leader_add.name_required";
        public const string PhoneInvalid = "leader_add.phone_invalid";
        public const string PhoneAmbiguous = "leader_add.phone_ambiguous";
        public const string RateLimited = "leader_add.rate_limited";
        public const string NothingChosen = "leader_add.nothing_chosen";
    }

    public static class Crm
    {
        public const string ClientNameRequired = "crm.client_name_required";
        public const string ClientEmailRequired = "crm.client_email_required";
        public const string ClientEmailInvalid = "crm.client_email_invalid";
        public const string ClientPhoneInvalid = "crm.client_phone_invalid";
        public const string ClientBlocked = "crm.client_blocked";
        public const string ClientNotFound = "crm.client_not_found";
        public const string MarketingConsentVersionInvalid = "crm.marketing_consent_version_invalid";
        public const string MarketingConsentChannelInvalid = "crm.marketing_consent_channel_invalid";
        public const string MarketingConsentBasisInvalid = "crm.marketing_consent_basis_invalid";
        public const string ClientDuplicate = "crm.client_duplicate";
        public const string ClientPhoneDuplicate = "crm.client_phone_duplicate";
        public const string MergeSameClient = "crm.merge_same_client";
        public const string MergeActorsDiffer = "crm.merge_actors_differ";
        public const string MergeSurvivorNotLinked = "crm.merge_survivor_not_linked";
        public const string MergeBlockedIntoActive = "crm.merge_blocked_into_active";
        public const string ClientAlreadyMerged = "crm.client_already_merged";

        // Google v2 G1 (#10255) — the student import review: problems a row carries before it is created.
        public const string ImportPhoneExists = "crm.import.phone_exists";
        public const string ImportEmailExists = "crm.import.email_exists";
        public const string ImportTooManyRows = "crm.import.too_many_rows";
        public const string ImportRowNotCreated = "crm.import.row_not_created";
    }

    public static class Attendance
    {
        public const string InvalidStateTransition = "attendance.invalid_state_transition";
    }

    public static class Notification
    {
        public const string ChannelNotConfigured = "notification.channel_not_configured";
        public const string DuplicateRequest = "notification.duplicate_request";
        public const string RecipientNotResolved = "notification.recipient_not_resolved";
        public const string DeliveryFailed = "notification.delivery_failed";
        public const string NotFound = "notification.not_found";
        public const string InvalidRecipientRef = "notification.invalid_recipient_ref";
        // DEC-366 — a request with no studio is addressed to a person (`actor:`); a `client:` ref is a CRM row of a studio and has no meaning without one.
        public const string StudioLessRequiresActorRecipient = "notification.studio_less_requires_actor_recipient";
        // DEC-265 (D22-R5) — «Як пройшло?» is never pushed; a request for it on the web-push channel is refused where every request enters.
        public const string PushNotAllowed = "notification.push_not_allowed";
        // #6412 — the recipient IS resolved; they simply have no address bound on this channel (no
        // Telegram binding, no active Messenger binding). Distinct from RecipientNotResolved, which
        // means the reference itself could not be resolved to anyone.
        public const string RecipientHasNoAddress = "notification.recipient_has_no_address";
        // #8687 (AUD-NOTI-008) — keys the module already threw as bare literals (the Domain layer cannot reference this assembly),
        // registered so the localizer stops answering "Error: <code>". The literals and these values must stay equal;
        // NotificationsThrownKeysAreRegisteredGuardTests holds them to it.
        public const string PreferenceUpdateDenied = "notification.preference_update_denied";
        public const string QuietHoursEmptyWindow = "notification.quiet_hours_empty_window";
        // DEC-305 / DEC-306 (#7559) — the operator's «Повторити зараз» and «Відкинути» on a failed delivery.
        public const string OperatorReasonRequired = "notification.operator_reason_required";
        public const string NotFailed = "notification.not_failed";
        public const string RetryContentGone = "notification.retry_content_gone";
        public const string RetryPending = "notification.retry_pending";
        public const string QuietHoursUnknownPassThrough = "notification.quiet_hours_unknown_pass_through";
        public const string CountdownUnknownThreshold = "notification.countdown_unknown_threshold";
        public const string QuietHoursInvalidTimeZone = "notification.quiet_hours_invalid_timezone";
        public const string TenantIdNotApplicableForStudioLessRequest = "notification.tenant_id_not_applicable_for_studioless_request";
        public const string EmailMailboxRejected = "notification.email_mailbox_rejected";
        public const string EmailAddressInvalid = "notification.email_address_invalid";
        public const string EmailPlaintextRequired = "notification.email_plaintext_required";
        public const string EmailReplyToInvalid = "notification.email_reply_to_invalid";
        public const string HiddenBannerSlotRequired = "notifications.hidden_banner.slot_required";
        public const string HiddenBannerAlarmEpisodeRequired = "notifications.hidden_banner.alarm_episode_required";
    }

    // #8653 — a Web Push endpoint is a URL the server later calls; one that is not https or names a non-public host is refused.
    // #8687 — the aggregate's invariants thrown as literals (the Domain layer cannot reference this assembly): the literals and
    // these values must stay equal; NotificationsThrownKeysAreRegisteredGuardTests holds them to it.
    public static class PushSubscription
    {
        public const string EndpointInvalid = "push_subscription.endpoint_invalid";
        public const string ActorRequired = "push_subscription.actor_required";
        public const string FieldTooLong = "push_subscription.field_too_long";
    }

    // #10876 — what an Apple Wallet device registration may send wrong: an empty or oversized identifier or push token.
    public static class WalletPass
    {
        public const string DeviceInvalid = "wallet_pass.device_invalid";
    }

    // #3710 — why the Messenger channel does not collapse into Notification.DeliveryFailed the way
    // Telegram's does: each of these tells the studio a DIFFERENT thing it must go and do. "Connect a
    // Page", "the person has to write to you first", and "this template has no valid message tag" are
    // three separate remedies, and a single generic code would hide which one applies (#3672 — the
    // notification centre shows the failure code to the person it concerns).
    public static class Messenger
    {
        public const string PageNotConnected = "messenger.page_not_connected";
        public const string OutsideMessagingWindow = "messenger.outside_messaging_window";
        public const string TemplateNotApproved = "messenger.template_not_approved";
        public const string RecipientUnreachable = "messenger.recipient_unreachable";
    }

    // #13976 — a space's or a teacher's own Meta conversions connection.
    public static class AdsConversions
    {
        public const string DatasetIdInvalid = "ads_conversions.dataset_id_invalid";
        public const string TokenRequired = "ads_conversions.token_required";
        public const string TermsNotAccepted = "ads_conversions.terms_not_accepted";
        public const string TokenRefused = "ads_conversions.token_refused";
        public const string MetaUnreachable = "ads_conversions.meta_unreachable";
        public const string ChangedMeanwhile = "ads_conversions.changed_meanwhile";
        public const string NotAllowed = "ads_conversions.not_allowed";
        public const string ClickIdInvalid = "ads_conversions.click_id_invalid";
    }

    // #8687 — the Notifications module's action-item invariants, thrown as literals by ActionItem.Create.
    public static class ActionItem
    {
        public const string RecipientRequired = "action_item.recipient_required";
        public const string SubjectRequired = "action_item.subject_required";
        public const string DeadlineBeforeVisible = "action_item.deadline_before_visible";
        public const string SpaceRecipientTenantMismatch = "action_item.space_recipient_tenant_mismatch";
        public const string StudioLessRequiresActorRecipient = "action_item.studio_less_requires_actor_recipient";
    }

    public static class Shop
    {
        public const string ProductPriceInvalid = "shop.product_price_invalid";
        public const string ProductStockInvalid = "shop.product_stock_invalid";
        public const string ProductUnavailable = "shop.product_unavailable";
        public const string ProductOutOfStock = "shop.product_out_of_stock";
        public const string ProductNotFound = "shop.product_not_found";
        public const string OrderEmpty = "shop.order_empty";
        public const string OrderNotFound = "shop.order_not_found";
        public const string OrderNotCancellable = "shop.order_not_cancellable";
        public const string OrderQtyInvalid = "shop.order_qty_invalid";
        // #12073 — the loser of a race on one product or order row (ADR-0029 row version).
        public const string ConcurrentChange = "shop.concurrent_change";
    }

    public static class Payment
    {
        public const string AmountInvalid = "payment.amount_invalid";
        public const string InvalidSignature = "payment.invalid_signature";
        public const string OrderIdExists = "payment.order_id_exists";
        // #3443 — the ORDER's balance is already covered, whatever this particular reference has on it.
        // Distinct from OrderIdExists, which is about a duplicate provider-facing key, not about money.
        public const string OrderAlreadySettled = "payment.order_already_settled";
        // #7329 — the host's manual «Нагадати» (RequestReminder). Each names why there is nothing to remind about, or why not yet.
        public const string OrderNotFound = "payment.order_not_found";
        public const string OrderVoided = "payment.order_voided";
        public const string CouponAlreadyUsed = "payment.coupon_already_used";
        public const string CouponExpired = "payment.coupon_expired";
        public const string CouponPercentInvalid = "payment.coupon_percent_invalid";
        public const string OrderHasSettlements = "payment.order_has_settlements";
        public const string OrderLapsed = "payment.order_lapsed";
        public const string OrderRefunded = "payment.order_refunded";
        public const string OrderAttemptExpired = "payment.order_attempt_expired";
        public const string ReminderTooSoon = "payment.reminder_too_soon";
        public const string ReminderRequesterRequired = "payment.reminder_requester_required";
        // #5880 — a checkout asked for more than the order still owes.
        public const string AmountExceedsOutstanding = "payment.amount_exceeds_outstanding";
        // #4671 — a row already exists under this order reference, refusing a SECOND settlement of it.
        // The three host-initiated paths (cash, comp, POS) answered with this string as a literal and it
        // had no translation, so a host who hit it read «Error: payment.order_already_recorded» on screen.
        public const string OrderAlreadyRecorded = "payment.order_already_recorded";
        // #6396 (DEC-150) — an online attempt under this order is still Pending and can still settle, so a desk
        // settlement beside it would over-settle the order.
        public const string CheckoutStillOpen = "payment.checkout_still_open";
        // DEC-260 D23-K7 — the studio switched «приймаємо готівку» off, so a desk settlement in cash is refused.
        public const string CashNotAccepted = "payment.cash_not_accepted";
        // #6407 (DEC-151) — monobank issues its Tap-to-Phone integrator id to FlowOS; without it no charge link can
        // be built, so a terminal charge refuses before anything is written.
        public const string TerminalIntegratorNotConfigured = "payment.terminal_integrator_not_configured";
        // #2872/#6407 — the tenant's own in-person terminal rail (monobank or PrivatBank) is not Connected. Was a
        // raw string literal with no DomainErrorLocalizer entry until #6424 gave it both: no UI caller could reach
        // it before that task (InitiatePosChargeHandler/StartMonobankTerminalChargeHandler had none), so the gap
        // was invisible.
        public const string PosProviderNotConnected = "payment.pos_provider_not_connected";
        // #6406 — MonobankTerminalCredential's refusal (a missing part, or a terminal id that is not MT…). The
        // Domain VO throws the same literal: Domain cannot reference this Application-layer class.
        public const string MonobankTerminalCredentialInvalid = "payment.monobank_terminal_credential_invalid";
        // #6427/DEC-151 point 8 — Connect/Rotate's own terminal/list verification. TokenRejected is monobank's
        // 403 FORBIDDEN; the other three are IMonobankTerminalCredentialVerifier's own refusals.
        public const string MonobankTerminalTokenRejected = "payment.monobank_terminal_token_rejected";
        public const string MonobankTerminalVerificationUnavailable = "payment.monobank_terminal_verification_unavailable";
        public const string MonobankTerminalNoneRegistered = "payment.monobank_terminal_none_registered";
        public const string MonobankTerminalMultipleRegistered = "payment.monobank_terminal_multiple_registered";
        // #6408 — a monobank Tap-to-Phone attempt on this order is still in progress at the terminal (or its status
        // could not be read), so a second link would risk two charges for one order.
        public const string TerminalChargeInProgress = "payment.terminal_charge_in_progress";
        // #6425 — monobank's T2P refund deeplink is keyed on the original charge's `rrn`, filled in only once
        // the statement is built. A refund started before that has nothing to key the refund on; refused inline
        // rather than polled for, since there is no documented SLA for when it appears.
        public const string TerminalRefundRrnUnavailable = "payment.terminal_refund_rrn_unavailable";
        public const string NotFound = "payment.not_found";
        public const string InvalidTransition = "payment.invalid_transition";
        public const string RefundRequiresCompleted = "payment.refund_requires_completed";
        public const string RefundAmountInvalid = "payment.refund_amount_invalid";
        public const string RefundRequiresRefundOwed = "payment.refund_requires_refund_owed";
        public const string RefundAlreadyPending = "payment.refund_already_pending";
        public const string LiqPayPublicKeyMissing = "payment.liqpay_public_key_missing";
        public const string OrderNotOverSettled = "payment.order_not_over_settled";
        public const string OrderNotFoundForRefund = "payment.order_not_found";
        public const string CreditRequiresLateSettlement = "payment.credit_requires_late_settlement";
        public const string CreditNeedsLiveBooking = "payment.credit_needs_live_booking";
        public const string CreditSeatTaken = "payment.credit_seat_taken";
        public const string CreditNotSupportedForSubject = "payment.credit_not_supported_for_subject";
        // INV-PAY-040 (#9066) — money that belongs to a payee is moved by that payee: the acting party of an
        // accept, a record or a refund is not the order's Payee.
        public const string ActorNotPayee = "payment.actor_not_payee";
        public const string LiqPayNotConfigured = "payment.liqpay_not_configured";
        // #3881 — a demo tenant's deliberately fake LiqPay credential. Distinct from "not configured":
        // this studio is not misconfigured and nobody should reconnect anything, so the copy that asks an
        // owner to fix their keys would be a lie on a fixture that is working as intended.
        public const string LiqPayDemoCredential = "payment.liqpay_demo_credential";
        public const string MonobankNotConfigured = "payment.monobank_not_configured";
        public const string MonobankInvalidSignature = "payment.monobank_invalid_signature";
        public const string MonobankInvoiceCreateFailed = "payment.monobank_invoice_create_failed";
        // #5054 — a refund was requested for a rail with no refund implementation registered. Distinct
        // from "not configured": the studio's connection is fine, FlowOS simply cannot reverse a charge
        // on that provider yet. User-facing, because the host presses «Повернути» and must be told why
        // nothing happened rather than watching a refund that silently went to the wrong provider.
        public const string RefundProviderUnsupported = "payment.refund_provider_unsupported";
        // #5084 — a host pressed «Прийняти» on a SettlementKind.Refund row. Accept records money
        // RECEIVED; a refund row exists to send money OUT, so accepting one writes the opposite of what
        // happened into the ledger. User-facing because the row was offered to the host as acceptable
        // (it is Pending like any charge), so they must be told why the button did nothing rather than
        // meeting a raw key — #4671 again.
        public const string RefundNotAcceptable = "payment.refund_not_acceptable";
        // #5054 — two refund implementations claim the same rail. A composition mistake with no safe
        // resolution, so it refuses rather than picking one; localized because it surfaces through the
        // same host-facing catch as every other payment error, and a raw key on screen is #4671 again.
        public const string RefundProviderDuplicate = "payment.refund_provider_duplicate";
        public const string StoredMethodTokenRequired = "payment.stored_method_token_required";
        public const string StoredMethodTokenHashRequired = "payment.stored_method_token_hash_required";
        public const string StoredMethodNotFound = "payment.stored_method_not_found";
        // #5064 — the host's manual Accept lost a race against another writer (a webhook, the expiry
        // sweep) that changed this exact row between the host's read and their click. User-facing: the
        // host must be told to refresh and look again, not shown a raw key or a generic 500.
        public const string ConcurrentModification = "payment.concurrent_modification";
        // #5887 — a queued callback's own invariant: once it leaves Pending (Replayed, Expired, or
        // VerificationFailed) nothing may transition it again. Reached only by a defensive check —
        // the replay sweep's own query already filters to Pending rows — so this guards against a
        // future caller, not an expected runtime path. Not user-facing: the only caller that could
        // throw it (ReconcileMonobankInvoicesHandler's background replay sweep) catches and logs at
        // the per-row batch boundary rather than surfacing it through a Blazor page's
        // DomainErrorLocalizer.Localize(ex.Message), same as Subscription.NotFound above.
        public const string QueuedCallbackInvalidTransition = "payment.queued_callback_invalid_transition";
    }

    public static class Integration
    {
        // TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4410) — GoogleCalendarEventPayload's own invariant.
        // Not user-facing (#4627): both codes are caught and logged by the background pull/push sync
        // (PractitionerGoogleCalendarCall, GoogleCalendarAdapter) — never surfaced through a Blazor page's
        // DomainErrorLocalizer.Localize(ex.Message) — so no UI translation is needed, same as
        // Subscription.NotFound below.
        public const string GoogleCalendarEventInvalidRange = "integration.google_calendar_event_invalid_range";
        public const string GoogleCalendarRequestFailed = "integration.google_calendar_request_failed";

        // #3173 — GoogleOAuthClient's code<->token exchange. Not user-facing, same reasoning as the two
        // codes above: caught and logged by IntegrationsGoogleConnectEndpoints / the calendar sync
        // handlers, never surfaced through DomainErrorLocalizer.Localize(ex.Message). A
        // `_exchange`/`_refresh` grant suffix plus `_unreachable`/`_rejected`/`_unparseable`/`_no_subject`
        // is appended by the throwing call site, mirroring how GoogleCalendarApiException carries its
        // own detail.
        public const string GoogleOAuthTokenRequestFailed = "integration.google_oauth_token_request_failed";
    }

    public static class Membership
    {
        public const string VisitsInvalid = "membership.visits_invalid";
        public const string InvalidValidityPeriod = "membership.invalid_validity_period";
        public const string VisitsExhausted = "membership.visits_exhausted";
        public const string Expired = "membership.expired";
        public const string NotYetValid = "membership.not_yet_valid";
        public const string Frozen = "membership.frozen";
        public const string ExtensionNotLater = "membership.extension_not_later";
        public const string NotFound = "membership.not_found";
        public const string DoesNotCoverIndividualSession = "membership.does_not_cover_individual_session";

        // #3731 — MembershipPlan's own guards (MembershipPlan.EnsureSellable / repository lookups, #3729).
        // The Domain layer cannot reference these constants (they live in Application), so the aggregates
        // spell the same keys out as string literals; the constants exist so the admin plan-management UI
        // can localize them rather than show the raw code.
        public const string PlanNotFound = "membership.plan_not_found";
        // #7409 / DEC-241 — a plan's «діє на» set must name at least one area that is applied today, and a booking
        // is refused when the plan's areas do not include any area of the class.
        public const string DoesNotCoverClass = "membership.does_not_cover_class";
        public const string PlanScopeInvalid = "membership.plan_scope_invalid";
        public const string PlanNameInvalid = "membership.plan_name_invalid";
        public const string PlanVisitsInvalid = "membership.plan_visits_invalid";
        public const string PlanDurationInvalid = "membership.plan_duration_invalid";
        public const string PlanPriceInvalid = "membership.plan_price_invalid";
        public const string PlanPauseInvalid = "membership.plan_pause_invalid";
        public const string SeatsInvalid = "membership.seats_invalid";
        public const string NotShared = "membership.not_shared";
        public const string MemberExists = "membership.member_exists";
        public const string ChildrenNotAllowed = "membership.children_not_allowed";
        public const string MembersFull = "membership.members_full";
        public const string InviteUnavailable = "membership.invite_unavailable";
        public const string MemberNotFound = "membership.member_not_found";
        public const string NotAMember = "membership.not_a_member";
        public const string PlanFirstVisitStartInvalid = "membership.plan_first_visit_start_invalid";
        public const string PlanGiftMonthsInvalid = "membership.plan_gift_months_invalid";
        public const string PlanTermsInvalid = "membership.plan_terms_invalid";
        public const string PauseNotAllowed = "membership.pause_not_allowed";

        // #3733 — MembershipPurchase's own guards (MembershipPurchase.Request / Complete / Cancel), thrown
        // as literals for the reason above.
        public const string PlanNotAvailable = "membership.plan_not_available";
        // D52-X39 (#11551) — the gift purchase.
        public const string PlanNotGiftable = "membership.plan_not_giftable";
        public const string PurchaseIsGift = "membership.purchase_is_gift";
        public const string PurchaseNotAGift = "membership.purchase_not_a_gift";
        public const string PurchaseAlreadyCompleted = "membership.purchase_already_completed";
        public const string PurchaseCancelled = "membership.purchase_cancelled";
    }

    public static class Practitioner
    {
        public const string DisplayNameRequired = "practitioner.display_name_required";
        public const string DisplayNameTooLong = "practitioner.display_name_too_long";

        // #5737 — a value shaped like an email address is contact data, not a name, and DisplayName is
        // public (the directory row, the /p/{slug} hero).
        public const string DisplayNameLooksLikeEmail = "practitioner.display_name_looks_like_email";
        public const string ProfileNotFound = "practitioner.profile_not_found";
        public const string ProfileNotInDraft = "practitioner.profile_not_in_draft";
        public const string ProfileNotActive = "practitioner.profile_not_active";
        public const string ProfileAlreadyDeleted = "practitioner.profile_already_deleted";
        public const string ProfileDeleted = "practitioner.profile_deleted";
        public const string AtLeastOneDisciplineRequired = "practitioner.at_least_one_discipline_required";
        public const string DisciplineAlreadyAdded = "practitioner.discipline_already_added";
        public const string DisciplineNotFound = "practitioner.discipline_not_found";
        public const string CannotRemoveLastDisciplineWhileActive = "practitioner.cannot_remove_last_discipline_while_active";

        // #5318 — the cap on personal discipline selection (DisciplineSelectionLimit.Max, shared kernel).
        public const string TooManyDisciplines = "practitioner.too_many_disciplines";

        // #5129 — the owner-editable public handle behind /p/{slug}. Thrown by PractitionerSlug.From
        // (shape) and SetSlugHandler (uniqueness). The VO itself still spells the literals out: the
        // Domain layer cannot reference these constants, which live in Application.
        public const string SlugRequired = "practitioner.slug_required";
        public const string SlugLengthInvalid = "practitioner.slug_length_invalid";
        public const string SlugFormatInvalid = "practitioner.slug_format_invalid";
        public const string SlugLooksLikePhone = "practitioner.slug_looks_like_phone";
        public const string SlugAlreadyTaken = "practitioner.slug_already_taken";
        public const string SlugReserved = "practitioner.slug_reserved";

        // #5514 — one of the seven «Соцмережі» rows could not be resolved into an absolute URL: neither a
        // handle for a network that has a handle namespace, nor a URL on that network's own host. The
        // editor already refuses per row using the same value object, so this is the backstop for a write
        // that reached the handler another way — but it still needs a localizer entry, or the host renders
        // «Error: practitioner.social_link_invalid» at the person.
        public const string SocialLinkInvalid = "practitioner.social_link_invalid";

        // #2818 — the owner-declared practice-start year.
        public const string PracticeSinceInFuture = "practitioner.practice_since_in_future";
        public const string PracticeSinceTooEarly = "practitioner.practice_since_too_early";
        public const string PracticeSinceInvalid = "practitioner.practice_since_invalid";

        // #9311 — what the teacher writes about one discipline (★, «з 2012», «сертифікат або освіта»).
        public const string TooManyMainDisciplines = "practitioner.too_many_main_disciplines";
        public const string DisciplineSinceYearInFuture = "practitioner.discipline_since_year_in_future";
        public const string DisciplineSinceYearTooEarly = "practitioner.discipline_since_year_too_early";
        public const string DisciplineCredentialTooLong = "practitioner.discipline_credential_too_long";

        // #9311 — the teacher's own discipline (D49-D7) and its take-down (D49-D7a).
        public const string OwnDisciplineNameInvalid = "practitioner.own_discipline_name_invalid";
        public const string TooManyOwnDisciplines = "practitioner.too_many_own_disciplines";
        public const string OwnDisciplineIsSystem = "practitioner.own_discipline_is_system";
        public const string OwnDisciplineDirectionUnknown = "practitioner.own_discipline_direction_unknown";
        public const string DisciplineNotOwn = "practitioner.discipline_not_own";
        public const string TakedownReasonRequired = "practitioner.takedown_reason_required";

        // #9311 — «Для кого» (D49-D6); the sensitive four wait for the privacy review (DEC-354).
        public const string AudienceNotYetAvailable = "practitioner.audience_not_yet_available";
        public const string AudienceUnknown = "practitioner.audience_unknown";

        // #6311 — the teacher's own cancellation window for a venue-less booking.
        public const string InvalidCancellationWindow = "practitioner.invalid_cancellation_window";
    }

    // #5217 — the Relationships module's SECOND section here, not its first: `Relationships` below
    // already holds that module's follow-facet codes. The split is by code PREFIX, which is what a
    // reader matches an exception message against — `student.*` here, `follow.*` there — so a new
    // student-facet code belongs in this class even though it comes from the same module.
    public static class Student
    {
        public const string DisplayNameRequired = "student.display_name_required";
        public const string DisplayNameTooLong = "student.display_name_too_long";

        // #5806 — mirrors Practitioner.DisplayNameLooksLikeEmail (#5737): this DisplayName is read by
        // other actors (a host resolving a booking/reminder recipient's name).
        public const string DisplayNameLooksLikeEmail = "student.display_name_looks_like_email";
        public const string ProfileNotFound = "student.profile_not_found";

        // #5318 — the cap on personal discipline selection (DisciplineSelectionLimit.Max, shared kernel).
        public const string TooManyDisciplines = "student.too_many_disciplines";

        // DEC-153 piece 1 — the student's own consent to disclose a phone/email to teachers.
        public const string TeacherContactPhoneInvalid = "student.teacher_contact_phone_invalid";
        public const string TeacherContactEmailInvalid = "student.teacher_contact_email_invalid";
        public const string TeacherContactKindInvalid = "student.teacher_contact_kind_invalid";
    }

    // The same module's student-facet codes live in `Student` above (`student.*`); this class carries
    // the `follow.*` prefix only.
    // D24 §5b — the error keys of Conversations; the prefix is the module's name (D24-A0-7).
    public static class Conversations
    {
        public const string MessageEmpty = "conversations.message_empty";
        public const string MessageTooLong = "conversations.message_too_long";
        public const string ContextInvalid = "conversations.context_invalid";
        // #7874 — the sender has no right to the class they tried to attach. The same answer for a class that does not exist, so the key is no probe.
        public const string ContextNotPermitted = "conversations.context_not_permitted";
        // #7451 — «Написати записаним» refused: a class holds more people than one send may reach (a stop for a mistake, not a feature).
        public const string TooManyRecipients = "conversations.too_many_recipients";
        // #7450 (DEC-363) — user templates.
        public const string TemplateTitleEmpty = "conversations.template_title_empty";
        public const string TemplateTitleTooLong = "conversations.template_title_too_long";
        public const string TemplateSubstitutionUnknown = "conversations.template_substitution_unknown";
        public const string TemplateTitleTaken = "conversations.template_title_taken";
        public const string TemplateLimitReached = "conversations.template_limit_reached";
        public const string TemplateNotFound = "conversations.template_not_found";
        public const string NoBasis = "conversations.no_basis";
        // #14135 — the writer blocked the other side; the other side blocked the writer, who learns only that the message did not arrive; «Підтримка FlowOS» is nobody's to block.
        public const string BlockedByYou = "conversations.blocked_by_you";
        public const string NotDelivered = "conversations.not_delivered";
        public const string SupportCannotBeBlocked = "conversations.support_cannot_be_blocked";
        // #14135 — a complaint is about a message of the other side, or about the other side itself.
        public const string ReportInvalid = "conversations.report_invalid";
        public const string ReportReasonRequired = "conversations.report_reason_required";
        public const string ReportDetailsTooLong = "conversations.report_details_too_long";
        public const string ParticipantDeleted = "conversations.participant_deleted";
        public const string InvalidParties = "conversations.invalid_parties";
        public const string NotASupportThread = "conversations.not_a_support_thread";
        public const string InvalidTaskNumber = "conversations.invalid_task_number";
        public const string BasisMismatch = "conversations.basis_mismatch";
        public const string NotAParticipant = "conversations.not_a_participant";
        public const string TeamTooManyMentions = "conversations.team_too_many_mentions";
        public const string TeamNotifyLevelUnknown = "conversations.team_notify_level_unknown";
        // #12102 (D52-X60) — the founder's welcome was asked with a kind that is not one of the two.
        public const string WelcomeKindUnknown = "conversations.welcome_kind_unknown";
        public const string AuthorNotAuthorisedForSpace = "conversations.author_not_authorised_for_space";
    }

    public static class Relationships
    {
        // #4907 — the followed actor's own block. Thrown by FollowActorHandler when the would-be
        // follower has been blocked by the actor they're trying to follow.
        public const string FollowBlocked = "follow.blocked";

        // Session-interest requests (TRC-INTEREST-001). The first four are the aggregate's own invariants
        // (#6231), registered here once the command made them reachable (#6232).
        public const string SelfRequestForbidden = "relationships.self_request_forbidden";
        public const string WindowAlreadyPast = "relationships.window_already_past";
        public const string InterestRequestNotOpen = "relationships.interest_request_not_open";
        public const string InterestRequestNotYetExpirable = "relationships.interest_request_not_yet_expirable";
        public const string InterestNoteTooLong = "relationships.interest_note_too_long";
        // D52-X29 (#11658) — the optional «Що» of a request names no catalogue discipline.
        public const string InterestDisciplineUnknown = "relationships.interest_discipline_unknown";
        // #12147 layer 2a — «Коли», «Де» and «Подовжити» of the one «Шукаю» shape (D52-X63a).
        public const string SeekWhenRequired = "relationships.seek_when_required";
        public const string SeekWhenAmbiguous = "relationships.seek_when_ambiguous";
        public const string SeekCityUnknown = "relationships.seek_city_unknown";
        public const string SeekDistrictNotInCity = "relationships.seek_district_not_in_city";
        public const string InterestRequestNotRenewable = "relationships.interest_request_not_renewable";
        public const string InterestRequestNotAddressed = "relationships.interest_request_not_addressed";
        public const string SeekRequestLimit = "relationships.seek_request_limit";

        // «Шукаю», kind 2 — a space looks for a teacher (D52-X63c, #12156).
        public const string TeacherSeekNotFound = "relationships.teacher_seek_not_found";
        public const string TeacherSeekForbidden = "relationships.teacher_seek_forbidden";
        public const string TeacherSeekNotOpen = "relationships.teacher_seek_not_open";
        public const string TeacherSeekNotYetExpirable = "relationships.teacher_seek_not_yet_expirable";
        public const string TeacherSeekAlreadyOpen = "relationships.teacher_seek_already_open";
        public const string TeacherSeekAlreadyAnswered = "relationships.teacher_seek_already_answered";
        public const string TeacherSeekArrangementUnknown = "relationships.teacher_seek_arrangement_unknown";
        public const string TeacherSeekDemandCountInvalid = "relationships.teacher_seek_demand_count_invalid";

        // #6794 — linking the session that answers an Acknowledged request.
        public const string InterestRequestNotAcknowledged = "relationships.interest_request_not_acknowledged";
        public const string InterestRequestAlreadyLinked = "relationships.interest_request_already_linked";
        public const string LinkedSessionRequired = "relationships.linked_session_required";

        // INV-REL-008 — raised by the application check AND by the partial unique index, so a race answers
        // the same way as the ordinary case.
        public const string DuplicateInterestRequest = "relationships.duplicate_interest_request";
        // INV-REL-010.
        public const string TooManyOpenRequests = "relationships.too_many_open_requests";
        // #6232 owner decision: a block and a non-practitioner target answer IDENTICALLY, so the student
        // cannot tell that they have been blocked.
        public const string InterestRequestUnavailable = "relationships.interest_request_unavailable";
        // Missing, or not addressed to the acting actor. One code for both, so an id guess reveals nothing.
        public const string InterestRequestNotFound = "relationships.interest_request_not_found";

        // #6652 — a teacher's personal student invitation.
        public const string InviteeNameRequired = "relationships.invitee_name_required";
        public const string InviteeNameTooLong = "relationships.invitee_name_too_long";
        public const string InviteeContactRequired = "relationships.invitee_contact_required";
        public const string InviteeContactInvalid = "relationships.invitee_contact_invalid";
        public const string InvitationNotFound = "relationships.invitation_not_found";
        public const string InvitationExpired = "relationships.invitation_expired";
        public const string InvitationRevoked = "relationships.invitation_revoked";
        public const string InvitationAlreadyAccepted = "relationships.invitation_already_accepted";
        public const string SelfEdgeForbidden = "relationships.self_edge_forbidden";
        // #6663 — issuing (per teacher) and the anonymous /invite/{token} door (per IP) are both bounded.
        public const string InvitationRateLimited = "relationships.invitation_rate_limited";

        // Collaboration recommendations (TRC-COLLAB-RECOMMEND-001, #6775). The first four are the aggregate's own
        // invariants; the rest are the application layer's, because they look at siblings or at other aggregates.
        public const string SelfRecommendationForbidden = "relationships.self_recommendation_forbidden";
        public const string RecommendationNoteTooLong = "relationships.recommendation_note_too_long";
        public const string RecommendationNotOpen = "relationships.recommendation_not_open";
        public const string RecommendationNotYetExpirable = "relationships.recommendation_not_yet_expirable";
        // The recommender does not follow both sides, the practitioner has blocked them, or the target does not
        // exist — ONE code for all three, so a refusal reveals neither a block nor which ids are real.
        public const string RecommendationUnavailable = "relationships.recommendation_unavailable";
        // Raised for an Open row AND for a Dismissed one: a blocked retry must look like a duplicate, so the
        // recommender cannot learn that they were dismissed.
        public const string DuplicateRecommendation = "relationships.duplicate_recommendation";
        public const string TooManyOpenRecommendations = "relationships.too_many_open_recommendations";
        public const string AlreadyCollaborating = "relationships.already_collaborating";
        // Missing, or not addressed to the acting actor — one code for both, so an id guess reveals nothing.
        public const string RecommendationNotFound = "relationships.recommendation_not_found";

        // «Попросити контакти» (DEC-422, #11042). The first six are the aggregate's own refusals; the rest look at siblings or at other aggregates, so the handlers raise them.
        public const string ContactAskSelfForbidden = "relationships.contact_ask_self_forbidden";
        public const string ContactAskReasonTooLong = "relationships.contact_ask_reason_too_long";
        public const string ContactAskNotOpen = "relationships.contact_ask_not_open";
        public const string ContactOfferNotPending = "relationships.contact_offer_not_pending";
        public const string ContactAskChannelRequired = "relationships.contact_ask_channel_required";
        public const string ContactAskCooldown = "relationships.contact_ask_cooldown";
        public const string ContactAskerInvalid = "relationships.contact_asker_invalid";
        public const string ContactAskAlreadyOpen = "relationships.contact_ask_already_open";
        public const string ContactAlreadyShared = "relationships.contact_already_shared";
        // Missing, or not addressed to the acting person — ONE code for both, so a guessed id reveals nothing.
        public const string ContactAskNotFound = "relationships.contact_ask_not_found";

        // «Люди» (#6950) — the codes its row actions can raise from the owning handlers, registered so the list
        // can say them in words instead of showing the key.
        public const string NoClientRelationship = "relationships.no_client_relationship";
        public const string EdgeNotFound = "relationships.edge_not_found";
        public const string CannotBlockSelf = "follow.cannot_block_self";
    }

    public static class People
    {
        // «Люди» (#6950) — the action is not one this row offers (a stale menu, or a request the server did
        // not itself list as allowed). Web-layer key: the list composes aggregates, it owns no domain rule.
        public const string ActionNotAvailable = "people.action_not_available";
    }

    public static class Media
    {
        public const string UploadEmpty = "media.upload_empty";
        public const string UploadTooLarge = "media.upload_too_large";
        public const string ContentTypeNotAllowed = "media.content_type_not_allowed";
    }

    public static class Trust
    {
        public const string LedgerAlreadyExists = "trust.ledger_already_exists";
        public const string LedgerNotFound = "trust.ledger_not_found";
        public const string SignallerMustBeParticipant = "trust.signaller_must_be_participant";
        public const string SharedActRequiresTwoParticipants = "trust.shared_act_requires_two_participants";
        public const string MultiplierNotNeutral = "trust.multiplier_not_neutral";
        public const string WeightNotConfiguredForAct = "trust.weight_not_configured_for_act";
        public const string SubjectMustBeOpaque = "trust.subject_must_be_opaque";
    }

    public static class StudioCollaboration
    {
        public const string NotInvited = "studio_collaboration.not_invited";
        public const string NotActive = "studio_collaboration.not_active";
        public const string NotPaused = "studio_collaboration.not_paused";
        public const string AlreadyTerminal = "studio_collaboration.already_terminal";
        public const string ReasonCodeRequired = "studio_collaboration.reason_code_required";
        public const string PorukaAlreadyGranted = "studio_collaboration.poruka_already_granted";

        // #7438 / DEC-258 item 5 — ending is refused while the teacher still leads future classes of the space; they are handed to another leader first (DEC-255).
        public const string EndHasFutureClasses = "studio_collaboration.end_has_future_classes";

        // #5505 — the caller is neither the practitioner the collaboration is about nor the studio that
        // holds it. Reachable from the HTTP surface, so it is user-facing and localized like the rest.
        public const string NotAParty = "studio_collaboration.not_a_party";

        // #5544 — the caller IS a party, but not the one this transition belongs to. Distinct from
        // NotAParty on purpose: "you are not involved in this at all" and "this one is the other side's
        // to take" are different things to be told, and only the second is worth explaining.
        public const string NotTheAddressee = "studio_collaboration.not_the_addressee";
        public const string NotTheInitiator = "studio_collaboration.not_the_initiator";
        public const string NotTheStudio = "studio_collaboration.not_the_studio";

        // #5544 — resuming belongs to whoever paused. A pause the other side can lift on arrival is not
        // a pause; the unilateral way out of a collaboration is End, which either party always has.
        public const string NotThePausingParty = "studio_collaboration.not_the_pausing_party";

        // #5744 — the inviter holds BOTH identities this exact row would carry (their own practitioner
        // actor id, and Host of the target studio): a person asking their own studio for space, or a
        // studio inviting its own host onto its own roster. One person can legitimately be both a
        // practitioner and a studio's host (CollaborationParty's own remark) — just never both of THIS
        // SAME collaboration at once.
        public const string CannotBeOwnStudio = "studio_collaboration.cannot_be_own_studio";
    }

    public static class Content
    {
        // D36-K-C1 / DEC-314 (#7576): a page ends in one action. The last block, by order, must be a Cta.
        public const string ClosingActionRequired = "content.closing_action_required";
        public const string BlocksRequired = "content.blocks_required";
        public const string TitleRequired = "content.title_required";
        public const string SlugTaken = "content.slug_taken";
        public const string SlugInvalid = "content.slug_invalid";
        public const string InvalidStatusTransition = "content.invalid_status_transition";
        public const string PageNotFound = "content.page_not_found";
        public const string NotFound = "content.not_found";
        public const string BlockUnknownType = "content.block.unknown_type";
        public const string BlockInvalidHeadingLevel = "content.block.invalid_heading_level";
        public const string BlockTextTooLong = "content.block.text_too_long";
        public const string BlockImageAltTooLong = "content.block.image_alt_too_long";
        public const string BlockImageCaptionTooLong = "content.block.image_caption_too_long";
        public const string BlockCtaLabelTooLong = "content.block.cta_label_too_long";
        public const string BlockCtaLabelRequired = "content.block.cta_label_required";
        public const string BlockCtaUrlRequired = "content.block.cta_url_required";
        public const string BlockCtaUrlInvalid = "content.block.cta_url_invalid";
        public const string BlockEmbedUrlRequired = "content.block.embed_url_required";
        public const string BlockEmbedHostUnsupported = "content.block.embed_host_unsupported";
        public const string BlockImageRequired = "content.block.image_required";
        public const string BlockImageAltRequired = "content.block.image_alt_required";
        public const string BlockUrlTooLong = "content.block.url_too_long";
        public const string BlockCtaLiteralTelForbidden = "content.block.cta_literal_tel_forbidden";
    }

    /// <summary>
    /// Refusals a legal-document AUTHOR can hit — from the aggregate's own guards, and from the two
    /// conflicts only the database can see (<c>LegalDocumentRepository.SaveChangesAsync</c>).
    /// </summary>
    /// <remarks>
    /// The constants exist for the SHOWING side: the aggregate throws these as string literals, as every
    /// module's domain does, because a Domain project referencing this Application type would invert the
    /// layering. <c>LegalDocumentErrorCodeTests</c> holds the two copies to each other rather than
    /// trusting them to stay in step by hand.
    /// </remarks>
    public static class Legal
    {
        public const string NotFound = "legal.not_found";
        public const string DraftAlreadyExists = "legal.draft_already_exists";
        public const string DocumentIsPublished = "legal.document_is_published";
        public const string InvalidStatusTransition = "legal.invalid_status_transition";
        public const string TranslationRequired = "legal.translation_required";
        public const string LocaleMissing = "legal.locale_missing";
        public const string EffectiveDateInFuture = "legal.effective_date_in_future";
        public const string EffectiveDateTooSoon = "legal.effective_date_too_soon";
        public const string ActivationNotDue = "legal.activation_not_due";
        public const string LocaleInvalid = "legal.locale_invalid";
        public const string ReasonRequired = "legal.reason_required";
        public const string VersionInvalid = "legal.version_invalid";
        public const string AnnouncementPending = "legal.announcement_pending";

        // Raised by the TRANSLATION, not by the version — LegalDocumentTranslation.Create/Replace and
        // LegalBody. Both reach an author through the editor's per-locale fields (#3553), which is why
        // they are here: without a sentence the generic catch shows «legal.title_required» verbatim.
        public const string TitleRequired = "legal.title_required";
        public const string BodyTooLong = "legal.body_too_long";

        // #7534 (D32-K-L2, DEC-293) — «Що змінилося»: too long for a plate, or absent on a version that follows another.
        public const string ChangeSummaryTooLong = "legal.change_summary_too_long";
        public const string ChangeSummaryRequired = "legal.change_summary_required";

        // Raised only by a lost race, not by anything the author did wrong — so the message says "try
        // again", not "you cannot do this".
        public const string ConcurrentPublish = "legal.concurrent_publish";
        public const string ConcurrentChange = "legal.concurrent_change";
        public const string TranslationConflict = "legal.translation_conflict";
    }

    // #4477 — StartSubscriptionPurchaseHandler's own guards, the first Platform.Subscription errors this
    // shared localizer carries (nothing else in the module reaches the UI through it yet).
    public static class Subscription
    {
        public const string PlanNotPurchasable = "platform.subscription.plan_not_purchasable";
        public const string AlreadyExists = "platform.subscription.already_exists";

        // Raised by LiqPayBillingSignature (existing #3180 infra) when the platform merchant credential
        // is missing — surfaced to a real user for the first time by #4477's purchase CTA, so it needs a
        // sentence too, not just its two siblings above.
        public const string ProviderNotConfigured = "platform.billing.provider_not_configured";

        // #4482 — RequestSubscriptionCancellationHandler's own guard. Reachable by a real double-submit (a
        // second click before the first request's response lands), so it gets a sentence like
        // AlreadyExists, not just an internal caller-bug message.
        public const string CancellationAlreadyScheduled = "platform.subscription.cancellation_already_scheduled";

        // #4890 — no published public offer (or refund policy) to accept, so there is nothing to conclude a
        // contract UNDER. User-facing because the buyer is the one stopped: they clicked a live CTA and the
        // sale is refused for a reason that is ours, not theirs.
        public const string TermsNotPublished = "platform.subscription.terms_not_published";

        // D52-X66b (1), #12216 — «Спробувати Pro» on «Тариф»: the subject has had a subscription already (a lapsed trial is never re-granted).
        public const string TrialUnavailable = "platform.subscription.trial_unavailable";

        // #4890 — the editions the checkout displayed are no longer the ones in force (a new offer was
        // published while the page sat open). User-facing: the buyer must be shown the new edition and
        // accept THAT, so this asks them to look again rather than reporting a fault.
        public const string TermsChanged = "platform.subscription.terms_changed";
        public const string ChargeAlreadyInFlight = "platform.subscription.charge_already_in_flight";
        public const string ConcurrentUpdate = "platform.subscription.concurrent_update";
        public const string SuspendedByOperator = "platform.subscription.suspended_by_operator";
        public const string NotSuspendedByOperator = "platform.subscription.not_suspended_by_operator";

        // Caller-bug guard, not user-facing: RequestSubscriptionCancellationHandler is only ever reached
        // from a surface that already loaded a subscription, so "no row" here means a stale UI call, not a
        // real user scenario — no localization needed, same as the domain's own invalid_transition.
        public const string NotFound = "platform.subscription.not_found";
    }

    // #5246 — the codes EnrollmentDetail's own error slot actually surfaces (Enrollment.cs). Scoped to
    // what this task's UI reaches; LearningPath's own codes (editor-side, #5244) are left for that task
    // to add, not guessed at here.
    public static class Enrollment
    {
        // User-facing: Withdraw and MarkStepComplete both refuse once the enrollment is no longer Active
        // (already Completed or Withdrawn), and either can lose a race with another tab — the mockup's own
        // «Не вдалося: запис уже не активний» (docs/ui/components/EnrollmentDetail/mockup.html).
        public const string NotActive = "enrollment.not_active";

        // Caller-bug guard, not ordinarily reachable from the UI: MarkStepComplete is only ever called with
        // a StepId the loaded step list actually offered. Localized anyway (a stale tab reusing an id from
        // a curriculum whose step set changed underneath it is not impossible) rather than left to the
        // localizer's raw-code fallback.
        public const string StepNotInPath = "enrollment.step_not_in_path";

        // Caller-bug guard: reached only via an EnrollmentId the caller already has from a loaded row.
        public const string NotFound = "enrollment.not_found";

        // #5245 — EnrolStudentHandler's own two refusals, reached from EnrolSheet's body-handoff form
        // (CrmClientDetail's «Записати на шлях» action): the path picker only lists Published paths, so
        // PathNotPublished is a race (unpublished between load and submit) rather than an ordinarily
        // reachable state; AlreadyEnrolled is the real everyday case — the same client tapped twice, or
        // already holds an open enrollment in this curriculum from another tab.
        public const string PathNotPublished = "enrollment.path_not_published";
        public const string AlreadyEnrolled = "enrollment.already_enrolled";

        // DEC-146 (item 5 is DEC-154's) (#6304) — Enrollment.Enrol's owner rules. Unreachable from any surface until a teacher
        // can enrol students into their own plans (#6306); registered with the rule so that surface
        // cannot ship them untranslated.
        public const string SubjectKindMismatch = "enrollment.subject_kind_mismatch";
        public const string CannotEnrolInOwnPlan = "enrollment.cannot_enrol_in_own_plan";

        // #6306 — DEC-146 rule 4: a teacher may enrol only an actor who holds an open TeacherStudentEdge
        // with them. Raised by the Web layer (EnrollmentClient), which composes the Relationships read
        // BEFORE calling EnrolStudentHandler — LearningPaths itself never learns this code exists.
        public const string NoOpenTeacherEdge = "enrollment.no_open_teacher_edge";

        // D52-X77 — a personal plan is for one student; anyone else reads it as «not yours».
        public const string NotYourPlan = "enrollment.not_your_plan";

        // D52-J3 (#12528) — the teacher raises a student's level from the plan sheet; reached from a stale row.
        public const string LevelNotHigher = "enrollment.level_not_higher";
        public const string LevelOutOfRange = "enrollment.level_out_of_range";
    }

    public static class LearningPath
    {
        // DEC-146 rule 3 (#6305) — a step's lesson must belong to the plan's owner: the studio's page for a
        // studio plan, the teacher's own page for a teacher plan. The picker offers only those, so this is
        // reached from a stale tab or a page id the picker never listed — localized all the same.
        public const string StepContentOutOfScope = "learning_path.step_content_out_of_scope";

        // D52-J1 — the plan's discipline and an optional second; fixed with the form after the first enrolment.
        public const string DisciplineLocked = "learning_path.discipline_locked";
        public const string SecondDisciplineNeedsFirst = "learning_path.second_discipline_needs_first";
        public const string DisciplinesMustDiffer = "learning_path.disciplines_must_differ";
        public const string StepDisciplineTooLong = "learning_path.step_discipline_too_long";

        // D52-X77 — the student of a personal plan must be the kind of subject the owner enrols.
        public const string AudienceInvalid = "learning_path.audience_invalid";

        // D52-J3/J4 (#12528) — the levels and the hours goal edited on the plan sheet (boards LearningPlanLevels / LearningPlanHours).
        public const string FormLocked = "learning_path.form_locked";
        public const string LevelNameInvalid = "learning_path.level_name_invalid";
        public const string LevelNameDuplicate = "learning_path.level_name_duplicate";
        public const string HoursGoalOutOfRange = "learning_path.hours_goal_out_of_range";

        // D52-J4 (board LearningPlanStepSeries) — a step bound to no real series; reached only from a stale picker.
        public const string StepSeriesInvalid = "learning_path.step_series_invalid";
    }

    public static class Platform
    {
        // #6173 — DEC-094 rule 3/7: an online checkout link may only be OPENED (not merely held) by a
        // Pro payee. Was a raw string literal at four call sites (GenerateLiqPayCheckoutCommand,
        // CreateMonobankInvoiceCommand, ProEntitlementEndpointFilter, PaymentProviderConnectionsClient),
        // invisible to this file's own reflection-based localizer coverage guard — which is exactly how
        // it shipped with no en/uk translation and showed a studio-admin the raw "Error: platform.pro_required".
        public const string ProRequired = "platform.pro_required";

        // #7340 / DEC-221 item 3 — a plan's count limit was reached. Raised by the CONSUMER that counts (Leasing
        // for rentable halls, Scheduling for online classes), never by Platform, which only states the limit.
        public const string QuotaExceededRentableHalls = "platform.quota_exceeded.rentable_halls";
        public const string QuotaExceededOnlineClasses = "platform.quota_exceeded.online_classes";

        // D52-X66 / DEC-433 (#12216) — the payee took its online payments for this month. Raised by Payments at a NEW online order; an order
        // already started stays payable, and paying on site is never limited.
        public const string QuotaExceededOnlinePayments = "platform.quota_exceeded.online_payments";

        // D52-X66b (2) — a NEW class that can only be paid online, asked for after the teacher's online payments of the month were used up. Raised by Scheduling.
        public const string QuotaExceededPrepayClass = "platform.quota_exceeded.prepay_class";

        // D52-X66 (#12216) — a studio without Pro already has its three products on sale. Raised by Shop at a NEW product or at putting a discontinued one back.
        public const string QuotaExceededShopProducts = "platform.quota_exceeded.shop_products";

        // D52-X66 (#12216) — a studio without Pro already has its one site that may frame the booking widget. Raised by Booking at adding another.
        public const string QuotaExceededWidgetSites = "platform.quota_exceeded.widget_sites";
    }

    // D52-X39 (DEC-426) — the error keys of a gift membership.
    public static class Gift
    {
        public const string Invalid = "gift.invalid";
        public const string CodeInvalid = "gift.code_invalid";
        public const string NotFound = "gift.not_found";
        public const string PlanNameInvalid = "gift.plan_name_invalid";
        public const string RecipientNameInvalid = "gift.recipient_name_invalid";
        public const string WishTooLong = "gift.wish_too_long";
        public const string ValidMonthsInvalid = "gift.valid_months_invalid";
        public const string AlreadyActivated = "gift.already_activated";
        public const string Expired = "gift.expired";
        public const string Refunded = "gift.refunded";
        public const string NotIssued = "gift.not_issued";
        public const string NotDue = "gift.not_due";
    }

    public static class Gamification
    {
        public const string RuleLimitReached = "gamification.rule_limit_reached";
        public const string RuleNotFound = "gamification.rule_not_found";
        public const string RuleNotActive = "gamification.rule_not_active";
        public const string RuleThresholdInvalid = "gamification.rule_threshold_invalid";
        public const string RuleValueInvalid = "gamification.rule_value_invalid";
        public const string RulePercentInvalid = "gamification.rule_percent_invalid";
        public const string DiscountNeedsClient = "gamification.discount_needs_client";
        public const string RuleBadgeRequired = "gamification.rule_badge_required";
        public const string BadgeNameInvalid = "gamification.badge_name_invalid";
        public const string BadgeIconInvalid = "gamification.badge_icon_invalid";
        public const string BadgeDescriptionTooLong = "gamification.badge_description_too_long";
    }
}
