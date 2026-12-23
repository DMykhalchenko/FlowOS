// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

public interface IScheduleAdminClient
{
    Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken);
    Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken);
    // #5357 — createdByActorId: WHO is submitting this create call, so DEC-094 rule 2 can resolve a live
    // HostLease grant into practitioner ownership. Null (the default) keeps every caller that has no
    // notion of "the acting actor" (e.g. schedule import) studio-owned exactly as before.
    Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool openForBooking = true, PlatformActorId? createdByActorId = null, bool byInvitation = false, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null);

    // #7306 / DEC-204 item 7 — the event wizard's «Чернетка»: save an INCOMPLETE slot as a Draft. Only the
    // title is required (the organiser is the tenant, or the actor for a tenant-less practitioner draft);
    // everything else is optional and the aggregate's full invariants run when the draft is later opened for
    // booking, not now (CreateScheduleSlotDraftHandler). The draft is always a single Class — type, series and
    // cover are chosen when it is completed. Returns the new draft's id. Distinct from CreateSlotAsync's own
    // openForBooking:false, which goes through the strict ScheduleSlot.Create and so cannot carry a half-filled slot.
    Task<Guid> CreateSlotDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset? startUtc, DateTimeOffset? endUtc, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, FlowOS.Modules.Scheduling.Domain.ValueObjects.PlannedLeasedHall? rentedHall = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null);
    // #8531 — the draft of a repeating class: one lenient draft per occurrence, sharing a recurrence group; returns the ids in order.
    Task<IReadOnlyList<Guid>> CreateSlotSeriesDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null);

    // #6479 — the null-tenant create path CreateSlotAsync above cannot take: no hall/tenant to resolve,
    // and the practitioner IS the owner (SlotOwner.Practitioner, INV-SCH-005) rather than an optional
    // actor a tenant-scoped grant might override. A sibling method rather than widening CreateSlotAsync
    // itself — that call already carries a dozen hall/tenant-scoped parameters a venue-less create has
    // no use for (hallId, instructorId are both tenant-roster concepts; there is no roster with no tenant).
    Task<ScheduleSlotDto> CreateVenuelessSlotAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, string? location, GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool byInvitation = false, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null);
    // Edit-form prefill (#2173): the editable field set of one slot, tenant-scoped; null when not found.
    Task<SlotEditDto?> GetSlotForEditAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);
    // #6523 — the venue-less counterpart of GetSlotForEditAsync above: no TenantId (there is none), an
    // actorId instead, so the manage page's own load resolves through GetSlotForEditQuery's null-tenant
    // branch. Null when the slot does not exist OR is not this actor's own SlotOwner.Practitioner slot —
    // the two collapse to the same answer server-side (EditPlatformContentPage's own precedent).
    Task<SlotEditDto?> GetVenuelessSlotForEditAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken);
    // #3330 — eventType null = leave the stored type unchanged (matches instructorId's convention below).
    Task<ScheduleSlotDto> UpdateSlotAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType? eventType = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null);
    // #7317 E3 — «Це й наступні заняття»: the same edit applied to this class and to every later class of its series. The classes it could not change come back as
    // conflicts (with the domain's reason key) instead of failing the whole edit; the class the person opened is refused outright if it cannot be changed.
    Task<SeriesEditResult> UpdateSlotSeriesAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null);
    // #6523 — the venue-less counterpart of UpdateSlotAsync above: no hall/instructor/eventType concept
    // (the venue-less create form has none either), an actorId instead of a TenantId, re-checked
    // server-side against SlotOwner.Practitioner before anything is written.
    Task<ScheduleSlotDto> UpdateVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, long? priceKopecks, string? description, CancellationToken cancellationToken, bool? confidential = null, IReadOnlyList<string>? audiences = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null);
    // #5357 — same createdByActorId rule as CreateSlotAsync, applied once to every generated occurrence.
    Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, bool openForBooking = true, PlatformActorId? createdByActorId = null, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null);
    // #11698 — «hall · space» of the hall a practitioner's own class rents, for the locked «Де» row of its edit overview. The default (no name) is a test double's.
    Task<string> GetRentedPlaceNameAsync(Guid studioTenantId, Guid hallId, CancellationToken cancellationToken) => Task.FromResult(string.Empty);

    // #7431 — the venue-less counterpart of CreateSlotSeriesAsync (the event wizard's «особисто»): no tenant, so no hall and no instructor; the actor owns every occurrence.
    // The address and the point are the display place the occurrences share. Payment terms are the wizard's later slice.
    Task<IReadOnlyList<ScheduleSlotDto>> CreateVenuelessSeriesAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, string discipline, string? location, GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken cancellationToken, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null);
    Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);
    // #7431 / DEC-362 B-5 — the teacher's own venue-less draft placed in a studio's hall she rents: the owner stays her, the venue becomes the studio, and the command
    // refuses a draft that is not hers or a rental that does not cover the class. Opening it for booking is OpenSlotAsync, now under the studio's tenant.
    Task<ScheduleSlotDto> PlaceDraftInLeasedHallAsync(PlatformActorId actorId, Guid slotId, TenantId studioTenantId, Guid hallId, CancellationToken cancellationToken);

    // #7431 — the PRACTITIONER's door to opening a slot: no tenant, her own id, and the slot must be hers (a draft with no studio, or one placed in a hall she rents). OpenSlotAsync above is the
    // studio's door, authorised by the tenant id alone — a person opening a class in a rented hall must not go through it.
    Task<ScheduleSlotDto> OpenOwnSlotAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken, Guid? copiedFromSlotId = null);

    // #7431 — the step back of a publish that broke halfway: removes her own never-opened draft and nothing else.
    Task DiscardOwnDraftAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken);

    // #9204 — «Видалити чернетку»: a draft is removed outright, with no reason. The studio's door is the tenant; a venue-less draft carries no tenant and is the owning practitioner's (the handler re-checks).
    Task DeleteDraftAsync(TenantId? tenantId, PlatformActorId? actorId, Guid slotId, CancellationToken cancellationToken);
    // #6523 — the venue-less cancel, same actorId/ownership shape as
    // UpdateVenuelessSlotAsync.
    Task<ScheduleSlotDto> CancelVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string reasonCode, CancellationToken cancellationToken);
    // #8251 (PauseSheet) — «Пауза» / «Відновити» of the host's slot sheet (DEC-192 F2): a pause stops an open class and promises when it goes on,
    // no reason is asked. Tenant-scoped like the sheet; the domain refuses a class that is not open, has ended, or a promise that is not ahead.
    Task<ScheduleSlotDto> PauseSlotAsync(TenantId tenantId, Guid slotId, DateTimeOffset resumeAtUtc, CancellationToken cancellationToken);
    Task<ScheduleSlotDto> ResumeSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);
    // TRC-ICAL-FEED-001 (#5025) — the per-session half of the public iCal feed: include this one session
    // in the studio's feed, or hold it back. The feed-level token (enable/rotate/disable) is a different
    // aggregate in a different module and stays in PublicCalendarFeedSettingsBody.
    Task<ScheduleSlotDto> SetSlotIncludeInPublicFeedAsync(TenantId tenantId, Guid slotId, bool includeInPublicFeed, CancellationToken cancellationToken);

    Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);

    // The «Заняття» cell's window (#2532): every slot starting in [from, to], ANY status — drafts included,
    // which is the point: a draft class is invisible in the feed today.
    Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #2095 — uploads the class cover image via FlowOS.Media.MediaUploadService (same shape as
    // IHostCalendarClient.UploadHallPhotoAsync) and returns the media URL to carry into
    // CreateSlotAsync/UpdateSlotAsync/CreateSlotSeriesAsync.
    Task<string> UploadSlotCoverImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken);

    // #4338 — the paste/CSV schedule import (/admin/schedule/import). Parse reads the host's pasted table
    // into a per-row result set; confirm creates the rows the host accepted, each independently.
    Task<ScheduleImportResult> ParseImportAsync(TenantId tenantId, string rawInput, CancellationToken cancellationToken);

    // Google v2 G1 (#10255) — a Google Calendar .ics export as the same review's source. `studioTimeZoneId` is the zone the studio's wall-clock hours are in.
    Task<ScheduleImportResult> ParseIcsImportAsync(
        TenantId tenantId, string icsText, string studioTimeZoneId, DateOnly from, DateOnly until, int defaultCapacity, string? defaultDiscipline,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<ScheduleImportConfirmRowResult>> ConfirmImportAsync(IReadOnlyList<ScheduleImportConfirmRow> rows, CancellationToken cancellationToken);

    // #4471 — the studio-admin unavailable indicator (Feature #4401's read-only surfacing half, studio
    // side): does the slot's own instructor have a conflicting personal-calendar busy block over this
    // session? Deliberately answers only "unavailable or not" — HandleForStudioAsync's own DTO carries no
    // Title/reason/personal-event content, so this method cannot leak more than that even by accident.
    // False for an unassigned instructor or one with no linked platform identity: there is no personal
    // calendar to conflict with.
    Task<bool> HasPractitionerUnavailableConflictAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);

    // #5233 — the host's own descriptive view of one class (hero photo, teacher, hall, price), sourced
    // entirely from Scheduling-owned data (Hall, StudioInstructor) rather than EventDetailClient's
    // heavier cross-module composition. No status filter anywhere in the read path, so it resolves a
    // Draft slot exactly as it resolves any other. Null only when the slot does not exist in the tenant.
    Task<SlotHostDetailDto?> GetSlotHostDetailAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);
}
