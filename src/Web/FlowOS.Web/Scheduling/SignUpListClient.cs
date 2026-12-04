// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Compliance.Application.Commands;
using FlowOS.Modules.Compliance.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using FlowOS.Web.Components;
using FlowOS.Web.People;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

/// <summary>One person who signed up for a class, and what there is to reach them by (#3111).</summary>
/// <param name="HasPlatformAccount">
/// False = a CRM client with no platform identity. Surfaced because it explains why this person receives
/// no in-app notification — which is precisely why someone has to phone them.
/// </param>
/// <param name="BookingId">
/// #6223 — the CONFIRMED booking this entry is. Null for a waitlisted entry (a <c>WaitlistEntry</c> is not
/// a booking at all — there is no id to give). This is what lets a host SELECT a signed-up row for
/// transfer: the row already carries <see cref="ClientId"/> for the new booking, but a transfer must also
/// name which booking to release, and only a confirmed row has one.
/// </param>
/// <param name="Source">
/// #7256 — where a confirmed booking came from, as one line (<see cref="BookingSource"/>): the campaign's
/// source and name, else the referring site. Null when the booking carries no attribution, and always
/// null for a waitlisted entry. Words a visitor's URL supplied — shown, never vouched for.
/// </param>
/// <param name="AvatarRef">
/// #6709 — the person's own photo (<c>FlowOSUser.AvatarRef</c>, a media key) when the client has a platform
/// account that has one; null otherwise, and the row draws the initial. A face is shown only to this list's
/// audience (host / teaching instructor), exactly like the name beside it.
/// </param>
/// <param name="PhoneHidden">
/// #12097 (D52-X59a, board EventStudentActionsPhoneHidden) — the space's record holds a number, but the phone rule withheld it from THIS viewer
/// (the student did not open it, or the viewer is a teacher the rule does not reach), so <see cref="Phone"/> is null and the row says «номер
/// приховано» rather than offering nothing. False when there is no number at all: a row never claims to hide what does not exist.
/// </param>
public sealed record SignUpEntry(
    Guid ClientId,
    string DisplayName,
    string? Phone,
    string? Email,
    bool HasPlatformAccount,
    Guid? BookingId = null,
    string? AvatarRef = null,
    string? Source = null,
    bool PhoneHidden = false);

/// <summary>
/// A class's sign-up list, in two sections that share one row grammar and one authorization gate (#3121).
/// </summary>
/// <param name="SignedUp">Confirmed bookings, joined to their client.</param>
/// <param name="Waitlisted">
/// Still-queued waitlist entries, <b>in queue order</b> — the person at index 0 is the first a host calls
/// when a seat frees. Promoted and removed/expired entries are not here (the read is <c>Status == Queued</c>
/// only). A separate list, not a status flag on <see cref="SignUpEntry"/>, because the queue is a separate
/// aggregate (<c>WaitlistEntry</c>): there is no "Waitlisted" booking to fold into <paramref name="SignedUp"/>.
/// </param>
public sealed record SignUpListView(
    IReadOnlyList<SignUpEntry> SignedUp,
    IReadOnlyList<SignUpEntry> Waitlisted);

public interface ISignUpListClient
{
    /// <summary>
    /// Who signed up for this class and who is queued behind them, with contacts — or <c>null</c> when the
    /// viewer may not see it.
    ///
    /// <para><b>Null is a refusal, not an empty view.</b> A class nobody booked returns a view with two
    /// empty lists; a viewer without standing returns null, and the surface must not render the step at
    /// all. One gate covers both sections — the waitlist is not a second, separately-authorized read.</para>
    /// </summary>
    Task<SignUpListView?> GetAsync(Guid slotId, ClaimsPrincipal viewer, CancellationToken cancellationToken);
}

// Each operation resolves from a fresh DI child scope (ADR-0014 / #2453) rather than constructor-injecting
// handlers, so this never shares the circuit-scoped DbContext with the component that opened it.
public sealed class SignUpListClient : ISignUpListClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SignUpListClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<SignUpListView?> GetAsync(Guid slotId, ClaimsPrincipal viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var slot = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (slot is null) return null;

        if (!SignUpVisibility.MayView(slot, viewer)) return null;

        // #4952 — the sign-up roster is tenant-scoped end to end (GetSlotBookingsAsync below); a
        // venue-less slot has no roster to read yet (out of this issue's scope).
        if (slot.TenantId is not { } slotTenantId) return null;

        var tenantId = new TenantId(slotTenantId);
        var crm = sp.GetRequiredService<ICrmAdminClient>();

        // #12097 (D52-V2, D52-X59a) — the number on a row follows the client card's rule (HostPhoneRule), never the CRM record as such: the space's owner or administrator reads the space's rule
        // (with Release.Account.SpaceContactSharing on, a number that came from the account shows only while the student shares it with spaces; a number the space typed itself always shows,
        // DEC-032), the class's teacher reads the teacher's rule (DEC-391). MayView above has already proved the viewer's actor id parses.
        var viewerActor = new PlatformActorId(Guid.Parse(viewer.FindFirst(FlowClaimTypes.PlatformActorId)!.Value));
        var host = await sp.GetRequiredService<ISpaceAuthority>().IsOwnerOrAdminAsync(viewerActor, tenantId, cancellationToken).ConfigureAwait(false);
        var phones = new PhoneReader(sp, sp.GetRequiredService<IReleaseFlagGate>(), viewerActor, host);

        var bookings = await sp.GetRequiredService<IBookingAdminClient>()
            .GetSlotBookingsAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);

        var signedUp = new List<SignUpEntry>();
        var actorByClient = new Dictionary<Guid, Guid>();
        foreach (var booking in bookings)
        {
            // Confirmed only. `BookingStatus` is Requested | Confirmed | Cancelled — there is NO
            // "Waitlisted" booking: the queue is a separate aggregate (`WaitlistEntry`), read below via
            // GetSlotWaitlistQuery (#3121). An earlier draft of this method branched on a "Waitlisted"
            // status string, which could never be true — a guard that cannot fail, written while the spec
            // described a section the data could not yet fill.
            if (!string.Equals(booking.Status, nameof(BookingStatus.Confirmed), StringComparison.Ordinal))
                continue;

            if (await ResolveEntryAsync(crm, phones, tenantId, booking.ClientId, actorByClient, cancellationToken).ConfigureAwait(false) is { } entry)
                signedUp.Add(entry with { BookingId = booking.Id, Source = BookingSource.Describe(booking.Attribution) });
        }

        // #11449 — the confirmed list reads by name, as the teacher's «Присутні» does; nobody is listed in the order of a booking's id.
        // A row with no name goes last. The queue below is NOT sorted: its order is the point.
        signedUp = [.. signedUp.ByName(e => e.DisplayName, e => e.BookingId ?? Guid.Empty, e => e.ClientId)];

        // The queue, IN ORDER (GetSlotWaitlistQuery → GetQueuedBySlotAsync orders by Position). The order
        // is the point — the person at the top is the first call when a seat frees — so the foreach must
        // preserve it, and a client that cannot be resolved is skipped WITHOUT reordering the rest.
        var queued = await sp.GetRequiredService<GetSlotWaitlistQueryHandler>()
            .HandleAsync(new GetSlotWaitlistQuery(tenantId, new SlotId(slotId)), cancellationToken).ConfigureAwait(false);

        var waitlisted = new List<SignUpEntry>();
        foreach (var entry in queued)
        {
            if (await ResolveEntryAsync(crm, phones, tenantId, entry.ClientId, actorByClient, cancellationToken).ConfigureAwait(false) is { } resolved)
                waitlisted.Add(resolved);
        }

        // #6709 — one batched read for every face in both sections, never one query per row (#2681).
        var faces = actorByClient.Count == 0
            ? new Dictionary<Guid, string>()
            : await sp.GetRequiredService<FlowOS.Web.Profile.IPersonAvatarClient>()
                .GetManyAsync([.. actorByClient.Values.Distinct().Select(a => new PlatformActorId(a))], cancellationToken)
                .ConfigureAwait(false);
        SignUpEntry WithFace(SignUpEntry e) =>
            actorByClient.TryGetValue(e.ClientId, out var actor) && faces.TryGetValue(actor, out var face) ? e with { AvatarRef = face } : e;
        signedUp = [.. signedUp.Select(WithFace)];
        waitlisted = [.. waitlisted.Select(WithFace)];

        // #3128/#6142 — the disclosure-audit control, discharged: written by the read that returns the
        // data (Deferred Controls rule #2), once per view of THIS class's contact list that actually
        // discloses a contact — never per row, never on the refusal paths above (which all return null before
        // here), and never on a view that returns no contact either: a class nobody booked, or one whose
        // rows all had their phone withheld and carry no e-mail (#12097), discloses no one, so rule #4
        // ("the write goes only where data is actually returned") means no write here.
        if (signedUp.Concat(waitlisted).Any(e => e.Phone is not null || e.Email is not null))
        {
            var disclosures = sp.GetRequiredService<RecordContactDisclosureHandler>();
            await disclosures.HandleAsync(
                new RecordContactDisclosureCommand(tenantId, viewerActor, DisclosedSubjectRef.ForScheduleSlot(slotId)),
                cancellationToken).ConfigureAwait(false);
        }

        return new SignUpListView(signedUp, waitlisted);
    }

    // One resolution for both sections, so a queued person reads exactly as a confirmed one: same name
    // shape, same HasPlatformAccount rule that drives «без акаунта», same erasure exclusion. An erased
    // or missing client is skipped in both — a person who cannot be named and cannot be phoned is not a row.
    private static async Task<SignUpEntry?> ResolveEntryAsync(
        ICrmAdminClient crm, PhoneReader phones, TenantId tenantId, Guid clientId, Dictionary<Guid, Guid> actorByClient, CancellationToken cancellationToken)
    {
        var client = await crm.GetClientAsync(tenantId, clientId, cancellationToken).ConfigureAwait(false);
        if (client is null || client.IsErased) return null;
        if (client.LinkedActorId is { } linkedActor) actorByClient[client.Id] = linkedActor;

        var phone = await phones.ReadAsync(client, cancellationToken).ConfigureAwait(false);
        return new SignUpEntry(
            client.Id,
            $"{client.FirstName} {client.LastName}".Trim(),
            phone,
            string.IsNullOrWhiteSpace(client.Email) ? null : client.Email,
            client.LinkedActorId is not null,
            PhoneHidden: phone is null && !string.IsNullOrWhiteSpace(client.Phone));
    }

    private sealed record PhoneReader(IServiceProvider Sp, IReleaseFlagGate Release, PlatformActorId Viewer, bool Host)
    {
        public Task<string?> ReadAsync(ClientDto client, CancellationToken ct) => HostPhoneRule.ForViewerAsync(Sp, Release, client, Viewer, Host, ct);
    }
}

/// <summary>
/// Who may see a class's sign-up list, as a PURE function of the slot and the viewer's own identity
/// (#3111). Separated from the client so the rule can be tested directly rather than only through a
/// rendered surface — the same reason <c>notify-attention</c>'s decision lives in its own function.
/// </summary>
public static class SignUpVisibility
{
    // The gate, evaluated HERE and from the viewer's own identity — never from a flag the caller passes.
    // A caller that supplies both operands of its own gate is not gated (#2939's shape), and a gate that
    // lives only in the component is the same defect one layer up: #2523's ownership rule was inert for
    // months because it compared a studio-instructor row id to a PlatformActorId (#2719), and nothing
    // failed — the key simply never appeared for anyone.
    public static bool MayView(EventDetailDto slot, ClaimsPrincipal viewer)
        => MayView(slot.TenantId, slot.InstructorActorId, viewer);

    /// <summary>
    /// The rule for STANDING: may this person see this class's sign-ups at all. This is the
    /// authoritative gate and the only one that returns data.
    ///
    /// <para><b>EventDetail deliberately does NOT call this, and must not be "unified" with it.</b> The
    /// component asks a different question before OFFERING the key — <c>_canEdit</c>, which requires the
    /// <b>active Host facet</b> (#2762), not mere Host membership. Standing says "could this person see
    /// it"; the facet says "is that who they are being right now". Collapsing the two by calling this
    /// method from the component would delete the facet check and hand the studio's contact list to a
    /// host browsing their own student feed — found live on #3111 after exactly that gate was written
    /// role-based, and invisible to 977 green tests.</para>
    ///
    /// <para>So the asymmetry is the design, not drift: the component's condition is deliberately
    /// STRICTER than this one. It may never be looser.</para>
    /// </summary>
    // #4952 — nullable: a venue-less slot has no tenant, so the Host-of-tenant path below can never match
    // for one; the instructor-actor path still can.
    public static bool MayView(Guid? slotTenantId, Guid? instructorActorId, ClaimsPrincipal viewer)
    {
        var actorRaw = viewer.FindFirst(FlowClaimTypes.PlatformActorId)?.Value;
        if (!Guid.TryParse(actorRaw, out var actorId)) return false;

        // The class's own instructor — their own class only, never the studio's whole book. This compares
        // ACTOR to ACTOR (ADR-0016): an instructor row id is not a person and can never equal one.
        if (instructorActorId is { } instructor && instructor == actorId) return true;

        // The host of this tenant. Both halves are required: the role, and the tenant the claim names.
        // A student carries no tenant_id claim at all (they do not belong to a studio), so the tenant
        // match is meaningful rather than decorative — but a teacher of the same studio does carry one,
        // which is exactly why the Host role is asked as well.
        // Read through TryGetTenantId, never a hardcoded claim name: FlowClaimTypes carries BOTH a
        // snake_case and a camelCase spelling, so a literal "tenant_id" would silently refuse every host
        // whose principal happens to carry the other one.
        if (!viewer.IsInRole(FlowOSRoles.Host)) return false;
        return slotTenantId.HasValue
            && TenantIntegrationAdminEndpoints.TryGetTenantId(viewer, out var tenantId)
            && tenantId.Value == slotTenantId.Value;
    }
}
