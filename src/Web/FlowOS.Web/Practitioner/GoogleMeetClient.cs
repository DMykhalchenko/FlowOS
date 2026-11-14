// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

// DEC-406 (#10259), boards EventWhereOnlineMeet*: the Google Meet link of an online class, made when the class is saved. An online class cannot exist without its link (INV-SCH-008, and the
// database check ck_schedule_slots_online_link), so the order is: make the event with its Meet request in the instructor's calendar → take the link → create the class carrying it → record
// the event as synced, which the class's own calendar push then finds and skips. A failure at the first step creates nothing; a failure after it removes the event again.
public enum GoogleMeetFailure
{
    // The instructor has no usable Google connection.
    NotConnected,
    // The calendar to write to could not be made, or the token could not be used.
    Unavailable,
    // Google refused (the scope, the event) — a retry would be refused again.
    Refused,
    // Google accepted but gave no link in the time we waited, or failed for a reason that may pass.
    Failed,
}

public sealed record GoogleMeetCreated(string Url, PractitionerIntegrationId IntegrationId, string EventId, string CalendarId, bool UsesAppCalendar);

public sealed record GoogleMeetResult(GoogleMeetCreated? Created, GoogleMeetFailure? Failure)
{
    public static GoogleMeetResult Ok(GoogleMeetCreated created) => new(created, null);

    public static GoogleMeetResult Fail(GoogleMeetFailure failure) => new(null, failure);
}

public interface IGoogleMeetClient
{
    // Hidden with the release flag off; Unavailable when the person has no usable Google connection; Available otherwise. A database read, no call to Google.
    Task<GoogleMeetChoice> GetChoiceAsync(PlatformActorId actor, CancellationToken cancellationToken);

    // Makes the event with its Meet request in the instructor's calendar and returns the link. Nothing exists in FlowOS yet.
    // `slotId` is the id the class WILL be born with: the event is made under the event id derived from it (GoogleEventIds), so the class's own calendar push cannot add a second one.
    Task<GoogleMeetResult> CreateAsync(PlatformActorId instructor, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken);

    // The class now exists: record its event as synced, so the push of the class to the calendar skips it (no second event).
    Task RecordAsync(TenantId? tenantId, Guid slotId, GoogleMeetCreated created, CancellationToken cancellationToken);

    // The class could not be created after the event was: remove the event again. Best effort — a failure here is logged by the caller, never thrown.
    Task DiscardAsync(PlatformActorId instructor, GoogleMeetCreated created, CancellationToken cancellationToken);
}

// Each operation resolves what it needs from a fresh DI child scope (ADR-0014): the wizard and the schedule share a circuit.
public sealed class GoogleMeetClient : IGoogleMeetClient
{
    // Google creates the conference synchronously when measured (2026-11-14); a short wait covers the asynchronous case without holding the person's save for long.
    private const int LinkReadAttempts = 3;
    private static readonly TimeSpan LinkReadGap = TimeSpan.FromSeconds(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IReleaseFlagGate _flags;

    public GoogleMeetClient(IServiceScopeFactory scopeFactory, IReleaseFlagGate flags)
    {
        _scopeFactory = scopeFactory;
        _flags = flags;
    }

    public async Task<GoogleMeetChoice> GetChoiceAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.IntegrationsGoogleMeetLink))
            return GoogleMeetChoice.Hidden;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var integrations = scope.ServiceProvider.GetRequiredService<IPractitionerIntegrationRepository>();
        var integration = await integrations.FindAsync(actor, PractitionerIntegrationProvider.GoogleCalendar, cancellationToken).ConfigureAwait(false);
        return integration is { Status: PractitionerIntegrationStatus.Connected or PractitionerIntegrationStatus.Degraded }
            ? GoogleMeetChoice.Available
            : GoogleMeetChoice.Unavailable;
    }

    public async Task<GoogleMeetResult> CreateAsync(PlatformActorId instructor, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.IntegrationsGoogleMeetLink))
            return GoogleMeetResult.Fail(GoogleMeetFailure.Unavailable);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var prepared = await services.GetRequiredService<PrepareMeetEventHandler>().HandleAsync(instructor, cancellationToken).ConfigureAwait(false);
        if (prepared.Outcome == MeetEventPreparationOutcome.NotConnected)
            return GoogleMeetResult.Fail(GoogleMeetFailure.NotConnected);
        if (prepared.Outcome != MeetEventPreparationOutcome.Ready)
            return GoogleMeetResult.Fail(GoogleMeetFailure.Unavailable);

        var integrationId = prepared.IntegrationId!.Value;
        var time = services.GetRequiredService<TimeProvider>();
        var target = await services.GetRequiredService<PractitionerFlowOsCalendar>()
            .ResolveAsync(integrationId, prepared.UsesAppCalendar, prepared.FlowOsCalendarId, prepared.AccessToken!, cancellationToken).ConfigureAwait(false);
        if (target.CalendarId is not { } calendarId)
            return GoogleMeetResult.Fail(GoogleMeetFailure.Unavailable);

        // The same anti-corruption payload the class's own push uses: title, start, end, «Online» — no booking, student or payment data.
        var payload = new GoogleCalendarEventPayload(title, startUtc, endUtc, location: "Online", publicDescription: null, eventId: GoogleEventIds.ForSlot(slotId));
        var adapter = services.GetRequiredService<IGoogleCalendarAdapter>();
        var calls = services.GetRequiredService<PractitionerGoogleCalendarCall>();

        var insert = await calls
            .ExecuteAsync(integrationId, prepared.AccessToken!, (token, ct) => adapter.InsertEventWithMeetAsync(token, calendarId, payload, ct), time.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);
        if (insert.Outcome is not PractitionerGoogleCallOutcome.Succeeded || insert.Value is not { } inserted)
            return GoogleMeetResult.Fail(FailureOf(insert.Failure));

        var url = inserted.MeetUrl;
        for (var attempt = 1; url is null && attempt <= LinkReadAttempts; attempt++)
        {
            await Task.Delay(LinkReadGap, cancellationToken).ConfigureAwait(false);
            var read = await calls
                .ExecuteAsync(integrationId, prepared.AccessToken!, (token, ct) => adapter.GetMeetUrlAsync(token, calendarId, inserted.EventId, ct), time.GetUtcNow(), cancellationToken)
                .ConfigureAwait(false);
            url = read.Outcome is PractitionerGoogleCallOutcome.Succeeded ? read.Value : null;
        }

        var created = new GoogleMeetCreated(url ?? string.Empty, integrationId, inserted.EventId, calendarId, prepared.UsesAppCalendar);
        if (url is null)
        {
            // An event with no link is of no use: take it back out before the person tries again.
            await DeleteQuietlyAsync(calls, adapter, prepared.AccessToken!, created, time, cancellationToken).ConfigureAwait(false);
            return GoogleMeetResult.Fail(GoogleMeetFailure.Failed);
        }

        return GoogleMeetResult.Ok(created);
    }

    public async Task RecordAsync(TenantId? tenantId, Guid slotId, GoogleMeetCreated created, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var complete = scope.ServiceProvider.GetRequiredService<CompletePractitionerCalendarSyncHandler>();
        await complete
            .HandleAsync(
                new CompletePractitionerCalendarSyncCommand(tenantId, created.IntegrationId, slotId, created.EventId, null, created.UsesAppCalendar ? created.CalendarId : null),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task DiscardAsync(PlatformActorId instructor, GoogleMeetCreated created, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var prepared = await services.GetRequiredService<PrepareMeetEventHandler>().HandleAsync(instructor, cancellationToken).ConfigureAwait(false);
        if (prepared.Outcome != MeetEventPreparationOutcome.Ready)
            return;

        await DeleteQuietlyAsync(
            services.GetRequiredService<PractitionerGoogleCalendarCall>(), services.GetRequiredService<IGoogleCalendarAdapter>(), prepared.AccessToken!, created,
            services.GetRequiredService<TimeProvider>(), cancellationToken).ConfigureAwait(false);
    }

    private static Task DeleteQuietlyAsync(
        PractitionerGoogleCalendarCall calls, IGoogleCalendarAdapter adapter, string accessToken, GoogleMeetCreated created, TimeProvider time, CancellationToken cancellationToken)
        => calls.ExecuteAsync(
            created.IntegrationId, accessToken,
            async (token, ct) =>
            {
                await adapter.DeleteEventAsync(token, created.CalendarId, created.EventId, ct).ConfigureAwait(false);
                return true;
            },
            time.GetUtcNow(), cancellationToken);

    // A 400/403/404 from Google will be repeated; anything else may pass.
    private static GoogleMeetFailure FailureOf(Exception? failure)
        => (failure as GoogleCalendarApiException)?.StatusCode is 400 or 403 or 404 ? GoogleMeetFailure.Refused : GoogleMeetFailure.Failed;
}
