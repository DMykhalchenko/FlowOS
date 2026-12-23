// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Web.People;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// Resolves every handler and repository per operation from a fresh <see cref="IServiceScopeFactory"/>
/// child scope (ADR-0014). Constructor-injecting them binds this client to the circuit's single Scoped
/// DbContext, and two components querying at once then race on it — which is exactly what happened on
/// /me/feed: 31 «A second operation was started on this context instance» in five minutes, twice
/// desynchronising the Npgsql wire protocol (#3396). Every method must await INSIDE its scope; returning
/// the Task would dispose the scope before the query runs.
/// </summary>
public sealed class ScheduleAdminClient : IScheduleAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PendingSlotId? _pendingSlotId;

    public ScheduleAdminClient(IServiceScopeFactory scopeFactory, PendingSlotId? pendingSlotId = null)
    {
        _scopeFactory = scopeFactory;
        _pendingSlotId = pendingSlotId;
    }

    public async Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetTenantScheduleQueryHandler>();
        return await handler.HandleAsync(new GetTenantScheduleQuery(tenantId, PageRequest.Of(page, pageSize)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetHallsHandler>();
        var halls = await handler.HandleAsync(new GetHallsQuery(tenantId), cancellationToken).ConfigureAwait(false);

        // #11449 — one order for every screen, by the name read on the row (the database's collation is not the reader's): the first row is also the wizard's default space.
        return [.. halls.ByName(h => h.Name, h => h.Id)];
    }

    public async Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool openForBooking = true, PlatformActorId? createdByActorId = null, bool byInvitation = false, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreateScheduleSlotHandler>();
        return await handler.HandleAsync(new CreateScheduleSlotCommand(tenantId, title, startUtc, endUtc, capacity, discipline, InstructorId: ToInstructorId(instructorId), HallId: hallId is null ? null : new HallId(hallId.Value), PriceKopecks: priceKopecks, Description: description, CoverImageUrl: coverImageUrl, EventType: eventType, OpenForBooking: openForBooking, CreatedByActorId: createdByActorId, ByInvitation: byInvitation, Format: format, MeetingLink: meetingLink, MinBookings: minBookings, RemindBelow: remindBelow, Confidential: confidential, Audiences: audiences, WhatToBring: whatToBring, SlotId: _pendingSlotId?.Take(), Parts: ToParts(parts), CopiedFrom: ToSlotId(copiedFromSlotId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Guid> CreateSlotDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset? startUtc, DateTimeOffset? endUtc, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, FlowOS.Modules.Scheduling.Domain.ValueObjects.PlannedLeasedHall? rentedHall = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreateScheduleSlotDraftHandler>();
        var id = await handler.HandleAsync(
            new CreateScheduleSlotDraftCommand(tenantId, title, CreatedByActorId: createdByActorId, StartUtc: startUtc, EndUtc: endUtc, Capacity: capacity, Discipline: discipline, HallId: hallId is null ? null : new HallId(hallId.Value), InstructorId: ToInstructorId(instructorId), PriceKopecks: priceKopecks, Description: description, Format: format, MeetingLink: meetingLink, PaymentTerms: paymentTerms, MinBookings: minBookings, RemindBelow: remindBelow, Confidential: confidential, Audiences: audiences, WhatToBring: whatToBring, SlotId: _pendingSlotId?.Take(), RentedHall: rentedHall, Parts: ToParts(parts), CopiedFrom: ToSlotId(copiedFromSlotId)),
            cancellationToken).ConfigureAwait(false);
        return id.Value;
    }

    public async Task<IReadOnlyList<Guid>> CreateSlotSeriesDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreateSlotSeriesDraftHandler>();
        var ids = await handler.HandleAsync(
            new CreateSlotSeriesDraftCommand(tenantId, title, createdByActorId, startUtc, endUtc, frequency, untilUtc, occurrenceCount, capacity, discipline, HallId: hallId is null ? null : new HallId(hallId.Value), InstructorId: ToInstructorId(instructorId), PriceKopecks: priceKopecks, Description: description, Format: format, MeetingLink: meetingLink, PaymentTerms: paymentTerms, ExplicitStartsUtc: explicitStartsUtc, MinBookings: minBookings, RemindBelow: remindBelow, Confidential: confidential, Audiences: audiences, WhatToBring: whatToBring, Parts: ToParts(parts), CopiedFrom: ToSlotId(copiedFromSlotId)),
            cancellationToken).ConfigureAwait(false);
        return [.. ids.Select(id => id.Value)];
    }

    public async Task<ScheduleSlotDto> CreateVenuelessSlotAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, string? location, GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool byInvitation = false, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreateScheduleSlotHandler>();
        return await handler.HandleAsync(
            new CreateScheduleSlotCommand(
                TenantId: null, title, startUtc, endUtc, capacity, discipline,
                PriceKopecks: priceKopecks, Description: description, CreatedByActorId: createdByActorId,
                Location: location, GeoLocation: geoLocation, EventType: eventType, ByInvitation: byInvitation,
                Format: format, MeetingLink: meetingLink, PaymentTerms: paymentTerms, MinBookings: minBookings, RemindBelow: remindBelow, Confidential: confidential, Audiences: audiences, WhatToBring: whatToBring, SlotId: _pendingSlotId?.Take(), Parts: ToParts(parts), CopiedFrom: ToSlotId(copiedFromSlotId)),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<SlotEditDto?> GetSlotForEditAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetSlotForEditHandler>();
        return await handler.HandleAsync(new GetSlotForEditQuery(tenantId, new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<SlotEditDto?> GetVenuelessSlotForEditAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetSlotForEditHandler>();
        return await handler.HandleAsync(new GetSlotForEditQuery(TenantId: null, new ScheduleSlotId(slotId), RequestingActorId: actorId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScheduleSlotDto> UpdateSlotAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType? eventType = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UpdateScheduleSlotHandler>();
        return await handler.HandleAsync(new UpdateScheduleSlotCommand(tenantId, new ScheduleSlotId(slotId), title, startUtc, endUtc, capacity, HallId: hallId is null ? null : new HallId(hallId.Value), Discipline: discipline, PriceKopecks: priceKopecks, Description: description, CoverImageUrl: coverImageUrl, InstructorId: ToInstructorId(instructorId), EventType: eventType, MinBookings: minBookings, Confidential: confidential, Audiences: audiences, WhatToBring: whatToBring, Location: location, Parts: ToParts(parts)), cancellationToken).ConfigureAwait(false);
    }

    // The event type is NOT sent: a series cannot be retyped (ScheduleSlot.SetEventType refuses claiming or abandoning Series), and the wizard locks that control for one.
    public async Task<SeriesEditResult> UpdateSlotSeriesAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UpdateScheduleSlotSeriesHandler>();
        return await handler.HandleAsync(
            new UpdateScheduleSlotSeriesCommand(new UpdateScheduleSlotCommand(
                tenantId, new ScheduleSlotId(slotId), title, startUtc, endUtc, capacity, HallId: hallId is null ? null : new HallId(hallId.Value), Discipline: discipline,
                PriceKopecks: priceKopecks, Description: description, CoverImageUrl: coverImageUrl, InstructorId: ToInstructorId(instructorId), MinBookings: minBookings, Confidential: confidential, Audiences: audiences, WhatToBring: whatToBring, Location: location, Parts: ToParts(parts))),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> GetRentedPlaceNameAsync(Guid studioTenantId, Guid hallId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await RentedPlaceName.ReadAsync(scope.ServiceProvider, new TenantId(studioTenantId), new HallId(hallId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScheduleSlotDto> UpdateVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, long? priceKopecks, string? description, CancellationToken cancellationToken, bool? confidential = null, IReadOnlyList<string>? audiences = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UpdateScheduleSlotHandler>();
        return await handler.HandleAsync(
            new UpdateScheduleSlotCommand(TenantId: null, new ScheduleSlotId(slotId), title, startUtc, endUtc, capacity, Discipline: discipline, PriceKopecks: priceKopecks, Description: description, RequestingActorId: actorId, MinBookings: minBookings, Confidential: confidential, Audiences: audiences, WhatToBring: whatToBring, Location: location, Parts: ToParts(parts)),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, bool openForBooking = true, PlatformActorId? createdByActorId = null, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreateSlotSeriesHandler>();
        return await handler.HandleAsync(new CreateSlotSeriesCommand(tenantId, title, startUtc, endUtc, capacity, frequency, discipline, untilUtc, occurrenceCount, InstructorId: ToInstructorId(instructorId), HallId: hallId is null ? null : new HallId(hallId.Value), PriceKopecks: priceKopecks, Description: description, CoverImageUrl: coverImageUrl, OpenForBooking: openForBooking, CreatedByActorId: createdByActorId, Format: format, MeetingLink: meetingLink, ExplicitStartsUtc: explicitStartsUtc, MinBookings: minBookings, RemindBelow: remindBelow, Confidential: confidential, Audiences: audiences, WhatToBring: whatToBring, Parts: ToParts(parts), CopiedFrom: ToSlotId(copiedFromSlotId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ScheduleSlotDto>> CreateVenuelessSeriesAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, string discipline, string? location, GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken cancellationToken, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreateSlotSeriesHandler>();
        return await handler.HandleAsync(
            new CreateSlotSeriesCommand(
                TenantId: null, title, startUtc, endUtc, capacity, frequency, discipline, untilUtc, occurrenceCount,
                PriceKopecks: priceKopecks, Description: description, CreatedByActorId: createdByActorId,
                Format: format, MeetingLink: meetingLink, Location: location, GeoLocation: geoLocation, PaymentTerms: paymentTerms, ExplicitStartsUtc: explicitStartsUtc, MinBookings: minBookings, RemindBelow: remindBelow, Confidential: confidential, Audiences: audiences, WhatToBring: whatToBring, Parts: ToParts(parts), CopiedFrom: ToSlotId(copiedFromSlotId)),
            cancellationToken).ConfigureAwait(false);
    }

    private static IReadOnlyList<SlotPartInput>? ToParts(IReadOnlyList<WizardPart>? parts)
        => parts is null ? null : [.. parts.Select(part => new SlotPartInput(part.Discipline, ToInstructorId(part.LeaderId), part.Minutes))];

    private static ScheduleSlotId? ToSlotId(Guid? slotId)
        => slotId is { } id ? new ScheduleSlotId(id) : null;

    // #3261 — the form carries the instructor as a plain Guid (the Web layer holds no Scheduling ids);
    // wrap it at the boundary. Null means "no instructor named", which the domain still allows: the
    // requirement is a Web-layer rule, InstructorId stays nullable on ScheduleSlot.
    private static StudioInstructorId? ToInstructorId(Guid? instructorId)
        => instructorId is { } id ? new StudioInstructorId(id) : null;

    // #2095 — mirrors IHostCalendarClient.UploadHallPhotoAsync exactly: buffer the stream, upload via
    // MediaUploadService, return the media URL for the caller to carry into the create/update commands.
    public async Task<string> UploadSlotCoverImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var uploads = scope.ServiceProvider.GetRequiredService<MediaUploadService>();
        var mediaRef = await uploads.UploadAsync(
            new MediaContent(buffer.ToArray(), contentType),
            // PublicTenant, not Tenant (#4113, same fix as #4109): the cover image is rendered on the
            // anonymous public classes/booking page, so it must stay readable without a tenant claim.
            MediaScope.ForPublicTenant(tenantId),
            cancellationToken).ConfigureAwait(false);
        return $"/media/{mediaRef}";
    }

    public async Task<ScheduleImportResult> ParseImportAsync(TenantId tenantId, string rawInput, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ParseScheduleImportHandler>();
        return await handler.HandleAsync(new ParseScheduleImportCommand(tenantId, rawInput), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScheduleImportResult> ParseIcsImportAsync(
        TenantId tenantId, string icsText, string studioTimeZoneId, DateOnly from, DateOnly until, int defaultCapacity, string? defaultDiscipline,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ParseScheduleIcsHandler>();
        return await handler.HandleAsync(
            new ParseScheduleIcsCommand(tenantId, icsText, studioTimeZoneId, from, until, defaultCapacity, defaultDiscipline), cancellationToken).ConfigureAwait(false);
    }

    // The rows already carry a fully-built CreateScheduleSlotCommand each (tenant included), so this
    // takes no TenantId of its own — inventing a second one here would let the two disagree.
    public async Task<IReadOnlyList<ScheduleImportConfirmRowResult>> ConfirmImportAsync(
        IReadOnlyList<ScheduleImportConfirmRow> rows, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ConfirmScheduleImportHandler>();
        return await handler.HandleAsync(new ConfirmScheduleImportCommand(rows), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetTenantSlotsInWindowQueryHandler>();
        return await handler.HandleAsync(new GetTenantSlotsInWindowQuery(tenantId, from, to), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScheduleSlotDto> PlaceDraftInLeasedHallAsync(PlatformActorId actorId, Guid slotId, TenantId studioTenantId, Guid hallId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<PlaceDraftInLeasedHallHandler>();
        return await handler.HandleAsync(new PlaceDraftInLeasedHallCommand(new ScheduleSlotId(slotId), actorId, studioTenantId, new HallId(hallId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScheduleSlotDto> OpenOwnSlotAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken, Guid? copiedFromSlotId = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<OpenSlotForBookingHandler>();
        return await handler.HandleAsync(new OpenSlotForBookingCommand(null, new ScheduleSlotId(slotId), actorId, ToSlotId(copiedFromSlotId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task DiscardOwnDraftAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DiscardOwnDraftHandler>();
        await handler.HandleAsync(new DiscardOwnDraftCommand(new ScheduleSlotId(slotId), actorId), cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteDraftAsync(TenantId? tenantId, PlatformActorId? actorId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DeleteDraftSlotHandler>();
        await handler.HandleAsync(new DeleteDraftSlotCommand(tenantId, new ScheduleSlotId(slotId), actorId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<OpenSlotForBookingHandler>();
        return await handler.HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScheduleSlotDto> SetSlotIncludeInPublicFeedAsync(TenantId tenantId, Guid slotId, bool includeInPublicFeed, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetSlotIncludeInPublicFeedHandler>();
        return await handler.HandleAsync(
            new SetSlotIncludeInPublicFeedCommand(tenantId, new ScheduleSlotId(slotId), includeInPublicFeed),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScheduleSlotDto> PauseSlotAsync(TenantId tenantId, Guid slotId, DateTimeOffset resumeAtUtc, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<PauseSlotHandler>();
        return await handler.HandleAsync(new PauseSlotCommand(tenantId, new ScheduleSlotId(slotId), resumeAtUtc), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScheduleSlotDto> ResumeSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ResumeSlotHandler>();
        return await handler.HandleAsync(new ResumeSlotCommand(tenantId, new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScheduleSlotDto> CancelVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CancelSlotHandler>();
        return await handler.HandleAsync(new CancelSlotCommand(TenantId: null, new ScheduleSlotId(slotId), reasonCode, RequestingActorId: actorId), cancellationToken).ConfigureAwait(false);
    }

    // The availability handler takes a callback that queries the booking repository, so BOTH must come
    // from the SAME child scope and the handler must be awaited inside it — the callback runs during the
    // handler's execution, and returning the Task would dispose the scope out from under it.
    public async Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetClassAvailabilityQueryHandler>();
        var bookings = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
        return await handler.HandleAsync(
            new GetClassAvailabilityQuery(tenantId, new ScheduleSlotId(slotId)),
            id => bookings.CountConfirmedForSlotAsync(tenantId, new SlotId(id), cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> HasPractitionerUnavailableConflictAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var edit = await sp.GetRequiredService<GetSlotForEditHandler>()
            .HandleAsync(new GetSlotForEditQuery(tenantId, new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (edit?.InstructorId is not { } instructorId)
            return false;

        var instructors = await sp.GetRequiredService<IStudioInstructorRepository>()
            .GetByIdsAsync([new StudioInstructorId(instructorId)], cancellationToken)
            .ConfigureAwait(false);
        if (instructors.Count == 0 || instructors[0].LinkedActorId is not { } actorId)
            return false;

        var conflicts = await sp.GetRequiredService<FlowOS.Web.Practitioner.GetPractitionerCalendarConflictsHandler>()
            .HandleForStudioAsync(
                new FlowOS.Web.Practitioner.GetPractitionerCalendarConflictsQuery(actorId, edit.StartUtc, edit.EndUtc),
                tenantId, cancellationToken)
            .ConfigureAwait(false);
        return conflicts.Any(c => c.SessionId == slotId);
    }

    public async Task<SlotHostDetailDto?> GetSlotHostDetailAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetSlotHostDetailHandler>();
        var detail = await handler.HandleAsync(new GetSlotHostDetailQuery(tenantId, new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail?.InstructorActorId is not { } actorId)
            return detail;

        var avatarRef = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Profile.IPersonAvatarClient>()
            .GetAsync(new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false);
        return detail with { TeacherAvatarRef = avatarRef };
    }
}
