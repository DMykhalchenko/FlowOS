// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Notifications;

// A row of the «Сповіщення» cell (#2514): a notification request with its recipient already resolved to a
// human name. The Notifications module knows a RecipientRef ("client:<guid>") and never a name — CRM owns
// names — so the two reads are composed here, in the Web layer, not joined inside either module (#1904).
public sealed record TenantNotificationView(
    Guid Id,
    string Channel,
    string TemplateKey,
    string RecipientRef,
    string? RecipientDisplayName,
    string Status,
    DateTimeOffset RequestedAtUtc,
    // #5698 — the recipient's platform actor, so the Web layer can resolve their face: an "actor:<guid>"
    // ref carries it directly, a "client:<guid>" ref resolves it through the CRM client's own LinkedActorId
    // (unregistered/walk-in clients carry none). Null for a ref this client could not resolve at all.
    Guid? RecipientActorId = null);

public interface INotificationsAdminClient
{
    // The «Сповіщення» cell's window (#2514): every notification requested in [from, to], ANY status.
    // Replaces GetPendingAsync as the UI read — that one takes no page arguments at all and was the only
    // genuinely unbounded list in the /admin/* inventory.
    Task<IReadOnlyList<TenantNotificationView>> GetInWindowAsync(
        Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetPendingAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<NotificationDto>> RequestAsync(
        Guid tenantId,
        NotificationRequestInput input,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPreferencesAsync(
        Guid tenantId,
        string recipientId,
        CancellationToken cancellationToken);

    // #2678 — the preferences that belong to the PERSON, not to a studio. No tenantId, because the
    // notification these configure (`collaboration.invited`) is written under the tenant of a studio the
    // person has not met: there is no tenant to pass, and pretending otherwise is the bug.
    Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPlatformPreferencesAsync(
        Guid actorId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPlatformPreferenceAsync(
        Guid actorId,
        string notificationType,
        NotificationChannel channel,
        bool isEnabled,
        CancellationToken cancellationToken);

    // #2861 — the person's quiet-hours window. Per-actor and tenant-agnostic, like the platform preferences.
    Task<NotificationsAdminResult<QuietHoursDto>> GetQuietHoursAsync(
        Guid actorId,
        string fallbackTimeZoneId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<QuietHoursDto>> SetQuietHoursAsync(
        Guid actorId,
        bool isEnabled,
        TimeOnly start,
        TimeOnly end,
        string timeZoneId,
        CancellationToken cancellationToken);

    // DEC-267 — «Пропускати в тихі години»: the kinds the person lets through their window.
    Task<NotificationsAdminResult<QuietHoursDto>> SetQuietHoursExceptionsAsync(
        Guid actorId,
        QuietHoursPassThrough passThrough,
        string timeZoneId,
        CancellationToken cancellationToken);

    // #2862 — the person's digest cadence (off / daily). Per-actor, tenant-agnostic.
    Task<NotificationsAdminResult<DigestPreferenceDto>> GetDigestCadenceAsync(
        Guid actorId,
        CancellationToken cancellationToken);

    // D52-X27 (#11364) — whom the person is to events beyond the CRM and the roles: a student of a class booked without a studio, a leader who is an instructor linked to the account. Read here so the
    // groups of push types show to everyone who is told something, not only to a client of a space or a holder of the Teacher role.
    Task<PushRelations> GetPushRelationsAsync(Guid actorId, CancellationToken cancellationToken);

    Task<NotificationsAdminResult<DigestPreferenceDto>> SetDigestCadenceAsync(
        Guid actorId,
        DigestCadence cadence,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPreferenceAsync(
        Guid tenantId,
        string recipientId,
        string notificationType,
        NotificationChannel channel,
        bool isEnabled,
        CancellationToken cancellationToken);

    // #2863 — the studio's tenant-level notification defaults (StudioOwner/Admin). Tenant-scoped: the
    // defaults a recipient inherits when they have expressed no preference of their own.
    Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> GetTenantDefaultsAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> SetTenantDefaultsAsync(
        Guid tenantId,
        bool operationalEnabled,
        bool emailEnabledByDefault,
        bool telegramEnabledByDefault,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> SetTenantDefaultQuietHoursAsync(
        Guid tenantId,
        bool enabled,
        TimeOnly start,
        TimeOnly end,
        string timeZoneId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<int>> GetUnreadCountAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<bool>> MarkAllReadAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    // #7149 — the studios' logo media keys (Tenant.LogoRef, an opaque key, never a URL) for the studio rows of
    // the notification settings. A studio with no logo is simply absent from the result.
    Task<IReadOnlyDictionary<Guid, string>> GetStudioLogoRefsAsync(
        IReadOnlyCollection<Guid> tenantIds,
        CancellationToken cancellationToken);
}

// Each operation resolves its handler from a fresh DI child scope instead of constructor-injecting it, so
// overlapping calls from a page and its children never share (and race on) the one circuit-scoped
// DbContext — the hazard behind #2453. See ADR-0014, #2454. Migrated as part of the «Сповіщення» fold
// (#2514): folding this surface puts its read on the same Blazor circuit as the rest of the feed drum.
public sealed class NotificationsAdminClient : INotificationsAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public NotificationsAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<TenantNotificationView>> GetInWindowAsync(
        Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var notifications = await scope.ServiceProvider
            .GetRequiredService<GetTenantNotificationsInWindowQueryHandler>()
            .HandleAsync(new GetTenantNotificationsInWindowQuery(new TenantId(tenantId), from, to), cancellationToken)
            .ConfigureAwait(false);

        if (notifications.Count == 0) return [];

        // RecipientRef is a TYPED ref. Resolve the human name behind it so a raw GUID never reaches the cell
        // (§8, #2835): a "client:<guid>" via CRM (one batched read), an "actor:<guid>" via the person's
        // practitioner profile — collaboration.invited names the invited teacher that way (#2325/#2678), and
        // before this that row rendered the literal "actor:<guid>".
        var clientIds = notifications
            .Select(n => ParseTypedId(n.RecipientRef, "client:"))
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var clientNamesById = new Dictionary<Guid, string>();
        var clientActorIdsById = new Dictionary<Guid, Guid?>();
        if (clientIds.Count > 0)
        {
            var clients = await scope.ServiceProvider
                .GetRequiredService<GetClientsByIdsQueryHandler>()
                .HandleAsync(new GetClientsByIdsQuery(new TenantId(tenantId), clientIds), cancellationToken)
                .ConfigureAwait(false);

            foreach (var c in clients)
            {
                clientNamesById[c.Id] = $"{c.FirstName} {c.LastName}".Trim();
                clientActorIdsById[c.Id] = c.LinkedActorId;
            }
        }

        var actorIds = notifications
            .Select(n => ParseTypedId(n.RecipientRef, "actor:"))
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var actorNamesById = new Dictionary<Guid, string>();
        if (actorIds.Count > 0)
        {
            // No batched actor→name read exists (unlike the CRM one above); the window is small, so resolve
            // each distinct actor once. Sequential on purpose — one scope, one DbContext, no concurrent ops.
            //
            // An "actor:<guid>" recipient is not necessarily a practitioner — a booking reminder addresses
            // the student's own actor too, and a student has no PractitionerProfile (#2666 — the avatar hit
            // the identical gap: the face lives on FlowOSUser, keyed to the person, not to either role's
            // profile). Try the practitioner profile first, then the student profile, so this name lookup
            // covers the same person the avatar lookup above already resolves without knowing their role.
            var practitioners = scope.ServiceProvider.GetRequiredService<IPractitionerClient>();
            var students = scope.ServiceProvider.GetRequiredService<IStudentClient>();
            foreach (var actorId in actorIds)
            {
                var name = await ResolveActorNameAsync(
                    new PlatformActorId(actorId), practitioners, students, cancellationToken).ConfigureAwait(false);
                if (name is not null)
                    actorNamesById[actorId] = name;
            }
        }

        return notifications
            .Select(n => new TenantNotificationView(
                n.Id, n.Channel, n.TemplateKey, n.RecipientRef,
                ResolveName(n.RecipientRef, clientNamesById, actorNamesById),
                n.Status, n.RequestedAtUtc,
                ResolveActorId(n.RecipientRef, clientActorIdsById)))
            .ToList();
    }

    // Static and parameterized (not reading services off `this`) for the same reason IsReachableAsync is:
    // exercises the fallback directly with substituted clients, without standing up a DI scope.
    internal static async Task<string?> ResolveActorNameAsync(
        PlatformActorId actorId,
        IPractitionerClient practitioners,
        IStudentClient students,
        CancellationToken cancellationToken)
    {
        var profile = await practitioners.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (profile is not null && !string.IsNullOrWhiteSpace(profile.DisplayName))
            return PublicDisplayName.Sanitize(profile.DisplayName);

        var studentProfile = await students.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);
        // #5806 — this name is shown on a host-private surface to a DIFFERENT actor (the studio owner
        // resolving a notification's recipient), same cross-actor exposure the practitioner branch
        // above has — and StudentProfile carried no write-side email-shape guard at all until this
        // same change, so an existing row here is the more likely case, not the rarer one.
        return studentProfile is not null && !string.IsNullOrWhiteSpace(studentProfile.DisplayName)
            ? PublicDisplayName.Sanitize(studentProfile.DisplayName)
            : null;
    }

    private static Guid? ParseTypedId(string recipientRef, string prefix) =>
        recipientRef.StartsWith(prefix, StringComparison.Ordinal)
            && Guid.TryParse(recipientRef[prefix.Length..], out var id)
                ? id
                : null;

    private static string? ResolveName(
        string recipientRef,
        IReadOnlyDictionary<Guid, string> clientNamesById,
        IReadOnlyDictionary<Guid, string> actorNamesById)
    {
        if (ParseTypedId(recipientRef, "client:") is { } clientId && clientNamesById.TryGetValue(clientId, out var clientName))
            return clientName;
        if (ParseTypedId(recipientRef, "actor:") is { } actorId && actorNamesById.TryGetValue(actorId, out var actorName))
            return actorName;
        return null;
    }

    // #5698 — an "actor:<guid>" ref IS the platform actor already; a "client:<guid>" ref resolves through
    // the CRM client's own LinkedActorId (null for an unregistered/walk-in client — no face to resolve).
    private static Guid? ResolveActorId(string recipientRef, IReadOnlyDictionary<Guid, Guid?> clientActorIdsById)
    {
        if (ParseTypedId(recipientRef, "actor:") is { } actorId)
            return actorId;
        if (ParseTypedId(recipientRef, "client:") is { } clientId && clientActorIdsById.TryGetValue(clientId, out var linked))
            return linked;
        return null;
    }

    public async Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetPendingAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var notifications = await scope.ServiceProvider
            .GetRequiredService<GetPendingNotificationsQueryHandler>()
            .HandleAsync(new GetPendingNotificationsQuery(new TenantId(tenantId)), cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success(notifications);
    }

    public async Task<NotificationsAdminResult<NotificationDto>> RequestAsync(
        Guid tenantId,
        NotificationRequestInput input,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();

            // #5248 — ask the same reachability question the Telegram/Messenger dispatch workers ask,
            // BEFORE writing a row that can only fail three retries deep, invisibly, on the tenant-wide
            // «Сповіщення» feed rather than in front of the operator who just sent it.
            var tenant = new TenantId(tenantId);
            var reachable = await IsReachableAsync(
                tenant,
                input.RecipientRef.Trim(),
                input.Channel,
                scope.ServiceProvider.GetRequiredService<IClientRepository>(),
                scope.ServiceProvider.GetRequiredService<HostChannelReachability>(),
                cancellationToken).ConfigureAwait(false);
            if (!reachable)
                throw new InvalidOperationException(DomainErrorCodes.Notification.RecipientNotResolved);

            var notification = await scope.ServiceProvider
                .GetRequiredService<RequestNotificationHandler>()
                .HandleAsync(
                new RequestNotificationCommand(
                    tenant,
                    input.Channel,
                    input.TemplateKey.Trim(),
                    input.RecipientRef.Trim(),
                    input.CorrelationKey.Trim()),
                cancellationToken).ConfigureAwait(false);

            return NotificationsAdminResult<NotificationDto>.Success(notification);
        }
        catch (ArgumentException)
        {
            return NotificationsAdminResult<NotificationDto>.ValidationError(
                "Template key, recipient, and correlation key are required.");
        }
        catch (InvalidOperationException ex) when (ex.Message == "notification.channel_not_configured")
        {
            return NotificationsAdminResult<NotificationDto>.ValidationError(
                "The selected notification channel is not configured for this studio.");
        }
        catch (InvalidOperationException ex) when (ex.Message == "notification.duplicate_request")
        {
            return NotificationsAdminResult<NotificationDto>.ValidationError(
                "This notification request already exists.");
        }
        // #2708 — a rejection this client never named is still a rejection, not a dead page. The message
        // is the localizer's own (the same vocabulary the HTTP net uses), so the person reads a sentence
        // rather than a code — and an unknown code degrades to a generic line rather than «Error: x.y».
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            {
                return NotificationsAdminResult<NotificationDto>.ValidationError(
                    DomainErrorLocalizer.TryLocalize(ex.Message, out var message)
                        ? message
                        : "This action was refused.");
            }
        }
    }

    // #5248 — the request-side twin of TelegramNotificationDispatchWorker/MessengerNotificationDispatchWorker's
    // own precheck (#3893): ask whether the named recipient can actually be reached on THIS channel before
    // writing a row that would otherwise only fail, three retries deep, on a screen the sender has no reason
    // to check. Scoped to the channels HostChannelReachability actually gates (Telegram, Messenger) — Email
    // needs no binding and InApp is read in the product rather than delivered out of it, so both stay
    // reachable here exactly as they do for the host-addressed path; this gate only ever narrows what that
    // class already decides, never re-asks a weaker question of its own.
    //
    // Static and parameterized rather than reading services off `this` — exercises the branching directly
    // with substituted repositories, the same reason ProcessOneAsync on the dispatch workers is.
    internal static async Task<bool> IsReachableAsync(
        TenantId tenantId,
        string recipientRef,
        NotificationChannel channel,
        IClientRepository clients,
        HostChannelReachability reachability,
        CancellationToken cancellationToken)
    {
        if (channel is not (NotificationChannel.Telegram or NotificationChannel.Messenger))
            return true;

        // An unparsable ref is not this gate's job — RequestNotificationHandler's own guard rejects it with
        // the more specific notification.invalid_recipient_ref.
        if (!RecipientRef.TryParse(recipientRef, out var recipient))
            return true;

        var actorId = await NotificationRecipientReach
            .ResolveActorAsync(tenantId, recipient, clients, cancellationToken)
            .ConfigureAwait(false);
        if (actorId is null)
            return false;

        var reachableChannels = await reachability
            .FilterAsync([channel], tenantId, actorId.Value, cancellationToken)
            .ConfigureAwait(false);
        return reachableChannels.Count > 0;
    }

    public async Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPreferencesAsync(
        Guid tenantId,
        string recipientId,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var preferences = await scope.ServiceProvider
            .GetRequiredService<GetNotificationPreferencesQueryHandler>()
            .HandleAsync(new GetNotificationPreferencesQuery(new TenantId(tenantId), recipientId), cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>.Success(preferences);
    }

    public async Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPlatformPreferencesAsync(
        Guid actorId,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var preferences = await scope.ServiceProvider
            .GetRequiredService<IPlatformNotificationPreferenceRepository>()
            .GetByActorAsync(new PlatformActorId(actorId), cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>.Success(
            preferences.Select(NotificationPreferenceDto.From).ToList());
    }

    public async Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPlatformPreferenceAsync(
        Guid actorId,
        string notificationType,
        NotificationChannel channel,
        bool isEnabled,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var preference = await scope.ServiceProvider
                .GetRequiredService<SetPlatformNotificationPreferenceHandler>()
                .HandleAsync(
                    new SetPlatformNotificationPreferenceCommand(
                        new PlatformActorId(actorId), notificationType, channel, isEnabled, IsMandatory: false),
                    cancellationToken).ConfigureAwait(false);

            return NotificationsAdminResult<NotificationPreferenceDto>.Success(preference);
        }
        catch (InvalidOperationException ex) when (ex.Message == "notification.preference_update_denied")
        {
            return NotificationsAdminResult<NotificationPreferenceDto>.ValidationError(
                "This notification type is mandatory and cannot be disabled.");
        }
        // #2708 — a rejection this client never named is still a rejection, not a dead page. The message
        // is the localizer's own (the same vocabulary the HTTP net uses), so the person reads a sentence
        // rather than a code — and an unknown code degrades to a generic line rather than «Error: x.y».
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            {
                return NotificationsAdminResult<NotificationPreferenceDto>.ValidationError(
                    DomainErrorLocalizer.TryLocalize(ex.Message, out var message)
                        ? message
                        : "This action was refused.");
            }
        }
    }

    // #2861 — read the person's quiet-hours window; a person who never set one reads back the disabled
    // default (in their own timezone) so the UI has values to show. Repository read, no handler.
    public async Task<NotificationsAdminResult<QuietHoursDto>> GetQuietHoursAsync(
        Guid actorId,
        string fallbackTimeZoneId,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var quietHours = await scope.ServiceProvider
            .GetRequiredService<IQuietHoursRepository>()
            .FindAsync(new PlatformActorId(actorId), cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<QuietHoursDto>.Success(
            quietHours is null ? QuietHoursDto.Disabled(fallbackTimeZoneId) : QuietHoursDto.From(quietHours));
    }

    public async Task<NotificationsAdminResult<QuietHoursDto>> SetQuietHoursExceptionsAsync(
        Guid actorId,
        QuietHoursPassThrough passThrough,
        string timeZoneId,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var quietHours = await scope.ServiceProvider
                .GetRequiredService<SetQuietHoursExceptionsHandler>()
                .HandleAsync(
                    new SetQuietHoursExceptionsCommand(new PlatformActorId(actorId), passThrough, timeZoneId),
                    cancellationToken).ConfigureAwait(false);

            return NotificationsAdminResult<QuietHoursDto>.Success(quietHours);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return NotificationsAdminResult<QuietHoursDto>.ValidationError(
                DomainErrorLocalizer.TryLocalize(ex.Message, out var message) ? message : "This action was refused.");
        }
    }

    public async Task<NotificationsAdminResult<QuietHoursDto>> SetQuietHoursAsync(
        Guid actorId,
        bool isEnabled,
        TimeOnly start,
        TimeOnly end,
        string timeZoneId,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var quietHours = await scope.ServiceProvider
                .GetRequiredService<SetQuietHoursHandler>()
                .HandleAsync(
                    new SetQuietHoursCommand(new PlatformActorId(actorId), isEnabled, start, end, timeZoneId),
                    cancellationToken).ConfigureAwait(false);

            return NotificationsAdminResult<QuietHoursDto>.Success(quietHours);
        }
        // The window's own guards — an invalid timezone, an empty (start == end) window — surface as
        // dot-namespaced refusals; localize them into a sentence rather than leak the code (as #2708 did).
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return NotificationsAdminResult<QuietHoursDto>.ValidationError(
                DomainErrorLocalizer.TryLocalize(ex.Message, out var message) ? message : "This action was refused.");
        }
    }

    public async Task<PushRelations> GetPushRelationsAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var actor = new PlatformActorId(actorId);

        var bookings = await scope.ServiceProvider
            .GetRequiredService<FlowOS.Modules.Booking.Application.Queries.IBookingRepository>()
            .FindByActorSubjectAsync(actor, cancellationToken).ConfigureAwait(false);
        var instructors = await scope.ServiceProvider
            .GetRequiredService<FlowOS.Modules.Scheduling.Application.Queries.IStudioInstructorRepository>()
            .GetByLinkedActorIdsAsync([actor], cancellationToken).ConfigureAwait(false);

        // The read of «Мої оплати»: the person's own payments, in every space they are a client of and under their person.
        var clients = await scope.ServiceProvider
            .GetRequiredService<FlowOS.Modules.CRM.Application.Queries.IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(actor, cancellationToken).ConfigureAwait(false);
        var payments = await scope.ServiceProvider
            .GetRequiredService<FlowOS.Modules.Payments.Application.Queries.GetPersonPaymentsQueryHandler>()
            .HandleAsync(new FlowOS.Modules.Payments.Application.Queries.GetPersonPaymentsQuery(actor, clients.Select(c => c.Id.Value).ToList()), cancellationToken)
            .ConfigureAwait(false);

        // D52-X63r — «Заняття, які ви шукали» is seen with a «Шукаю» request open now or sent within the last 30 days (a withdrawn one is not read).
        var now = (scope.ServiceProvider.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        var seeking = await scope.ServiceProvider
            .GetRequiredService<FlowOS.Modules.Relationships.Application.Queries.ISessionInterestRequestRepository>()
            .GetSeekOfStudentAsync(actor, cancellationToken).ConfigureAwait(false);
        var hasSeek = seeking.Any(r => r.Status == FlowOS.Modules.Relationships.Domain.ValueObjects.RequestStatus.Open
            || r.RequestedAtUtc >= now - FlowOS.Modules.Relationships.Domain.Aggregates.SessionInterestRequest.ExpiresAfter);

        // D52-X63s — «Зали, які ви шукали» follows the same window for a «Шукаю зал» request, and is not read while its flag is off.
        var hasHallSeek = (scope.ServiceProvider.GetService<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>()?.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingSeekHall) ?? false)
            && await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Leasing.Application.Queries.IHallSeekRepository>()
                .HasRequestSinceAsync(actor, now - FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekRequest.ExpiresAfter, cancellationToken).ConfigureAwait(false);

        return new PushRelations(HasBookings: bookings.Count > 0, LeadsAClass: instructors.Count > 0, HasPaid: payments.Count > 0, HasSeek: hasSeek, HasHallSeek: hasHallSeek);
    }

    // #2862 — read the person's digest cadence; a person who never set one reads back Off. Repository read.
    public async Task<NotificationsAdminResult<DigestPreferenceDto>> GetDigestCadenceAsync(
        Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var preference = await scope.ServiceProvider
            .GetRequiredService<IDigestPreferenceRepository>()
            .FindAsync(new PlatformActorId(actorId), cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<DigestPreferenceDto>.Success(
            preference is null ? DigestPreferenceDto.Default() : DigestPreferenceDto.From(preference));
    }

    public async Task<NotificationsAdminResult<DigestPreferenceDto>> SetDigestCadenceAsync(
        Guid actorId, DigestCadence cadence, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var preference = await scope.ServiceProvider
            .GetRequiredService<SetDigestCadenceHandler>()
            .HandleAsync(new SetDigestCadenceCommand(new PlatformActorId(actorId), cadence), cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<DigestPreferenceDto>.Success(preference);
    }

    public async Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPreferenceAsync(
        Guid tenantId,
        string recipientId,
        string notificationType,
        NotificationChannel channel,
        bool isEnabled,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var preference = await scope.ServiceProvider
                .GetRequiredService<SetNotificationPreferenceHandler>()
                .HandleAsync(
                new SetNotificationPreferenceCommand(
                    new TenantId(tenantId), recipientId, notificationType,
                    channel, isEnabled, IsMandatory: false),
                cancellationToken).ConfigureAwait(false);

            return NotificationsAdminResult<NotificationPreferenceDto>.Success(preference);
        }
        catch (InvalidOperationException ex) when (ex.Message == "notification.preference_update_denied")
        {
            return NotificationsAdminResult<NotificationPreferenceDto>.ValidationError(
                "This notification type is mandatory and cannot be disabled.");
        }
        // #2708 — a rejection this client never named is still a rejection, not a dead page. The message
        // is the localizer's own (the same vocabulary the HTTP net uses), so the person reads a sentence
        // rather than a code — and an unknown code degrades to a generic line rather than «Error: x.y».
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            {
                return NotificationsAdminResult<NotificationPreferenceDto>.ValidationError(
                    DomainErrorLocalizer.TryLocalize(ex.Message, out var message)
                        ? message
                        : "This action was refused.");
            }
        }
    }

    // #2863 — read the tenant's notification defaults; a studio that never set them reads the effective
    // baseline (Operational on) so the admin surface has values to show. Repository read, no handler.
    public async Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> GetTenantDefaultsAsync(
        Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var defaults = await scope.ServiceProvider
            .GetRequiredService<ITenantNotificationDefaultsRepository>()
            .FindAsync(new TenantId(tenantId), cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<TenantNotificationDefaultsDto>.Success(
            defaults is null ? TenantNotificationDefaultsDto.Default : TenantNotificationDefaultsDto.From(defaults));
    }

    public async Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> SetTenantDefaultsAsync(
        Guid tenantId, bool operationalEnabled, bool emailEnabledByDefault, bool telegramEnabledByDefault,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var defaults = await scope.ServiceProvider
                .GetRequiredService<SetTenantNotificationDefaultsHandler>()
                .HandleAsync(
                    new SetTenantNotificationDefaultsCommand(
                        new TenantId(tenantId), operationalEnabled, emailEnabledByDefault, telegramEnabledByDefault),
                    cancellationToken)
                .ConfigureAwait(false);

            return NotificationsAdminResult<TenantNotificationDefaultsDto>.Success(defaults);
        }
        // The aggregate has no refusal today, but a future tenant-default invariant would surface here as a
        // dot-namespaced code — caught into a sentence so it never reaches the circuit's ErrorBoundary
        // (#2715), the same net the surface's other mutations rely on.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return NotificationsAdminResult<TenantNotificationDefaultsDto>.ValidationError(
                DomainErrorLocalizer.TryLocalize(ex.Message, out var message) ? message : "This action was refused.");
        }
    }

    // #2896 — set the tenant's default quiet-hours window. Unlike the on/off defaults above, the window IS
    // validated (an invalid tz / empty span is refused by QuietHoursWindow.Create), so its domain code is
    // localized into a sentence here rather than reaching the circuit's ErrorBoundary — same net as the
    // per-person SetQuietHoursAsync.
    public async Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> SetTenantDefaultQuietHoursAsync(
        Guid tenantId, bool enabled, TimeOnly start, TimeOnly end, string timeZoneId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var defaults = await scope.ServiceProvider
                .GetRequiredService<SetTenantDefaultQuietHoursHandler>()
                .HandleAsync(
                    new SetTenantDefaultQuietHoursCommand(new TenantId(tenantId), enabled, start, end, timeZoneId),
                    cancellationToken)
                .ConfigureAwait(false);

            return NotificationsAdminResult<TenantNotificationDefaultsDto>.Success(defaults);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return NotificationsAdminResult<TenantNotificationDefaultsDto>.ValidationError(
                DomainErrorLocalizer.TryLocalize(ex.Message, out var message) ? message : "This action was refused.");
        }
    }

    public async Task<NotificationsAdminResult<int>> GetUnreadCountAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var count = await scope.ServiceProvider
            .GetRequiredService<GetUnreadNotificationCountQueryHandler>()
            .HandleAsync(new GetUnreadNotificationCountQuery(new TenantId(tenantId)), cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<int>.Success(count);
    }

    public async Task<NotificationsAdminResult<bool>> MarkAllReadAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider
            .GetRequiredService<MarkNotificationsReadHandler>()
            .HandleAsync(new MarkNotificationsReadCommand(new TenantId(tenantId), DateTimeOffset.UtcNow), cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<bool>.Success(true);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetStudioLogoRefsAsync(
        IReadOnlyCollection<Guid> tenantIds, CancellationToken cancellationToken)
    {
        if (tenantIds.Count == 0) return new Dictionary<Guid, string>();

        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenants = scope.ServiceProvider
            .GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();

        var logos = new Dictionary<Guid, string>();
        foreach (var id in tenantIds.Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(id), cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(tenant?.LogoRef)) logos[id] = tenant.LogoRef;
        }
        return logos;
    }
}

public sealed record NotificationRequestInput(
    NotificationChannel Channel,
    string TemplateKey,
    string RecipientRef,
    string CorrelationKey);

public sealed record NotificationsAdminResult<T>(
    NotificationsAdminResultKind Kind,
    T? Value = default,
    string? Message = null)
{
    public static NotificationsAdminResult<T> Success(T value) =>
        new(NotificationsAdminResultKind.Success, value);

    public static NotificationsAdminResult<T> ValidationError(string message) =>
        new(NotificationsAdminResultKind.ValidationError, Message: message);

    public static NotificationsAdminResult<T> Failure(string message) =>
        new(NotificationsAdminResultKind.Failure, Message: message);
}

public enum NotificationsAdminResultKind
{
    Success,
    ValidationError,
    Failure
}

// D52-X27 — see GetPushRelationsAsync.
public sealed record PushRelations(bool HasBookings, bool LeadsAClass, bool HasPaid, bool HasSeek = false, bool HasHallSeek = false);
