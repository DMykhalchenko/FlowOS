using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using FlowOS.Web.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

/// <summary>One person who signed up for a class, and what there is to reach them by (#3111).</summary>
/// <param name="HasPlatformAccount">
/// False = a CRM client with no platform identity. Surfaced because it explains why this person receives
/// no in-app notification — which is precisely why someone has to phone them.
/// </param>
public sealed record SignUpEntry(
    Guid ClientId,
    string DisplayName,
    string? Phone,
    string? Email,
    bool HasPlatformAccount);

public interface ISignUpListClient
{
    /// <summary>
    /// Who signed up for this class, with contacts — or <c>null</c> when the viewer may not see it.
    ///
    /// <para><b>Null is a refusal, not an empty list.</b> A class nobody booked returns an empty list; a
    /// viewer without standing returns null, and the surface must not render the step at all.</para>
    /// </summary>
    Task<IReadOnlyList<SignUpEntry>?> GetAsync(Guid slotId, ClaimsPrincipal viewer, CancellationToken cancellationToken);
}

// Each operation resolves from a fresh DI child scope (ADR-0014 / #2453) rather than constructor-injecting
// handlers, so this never shares the circuit-scoped DbContext with the component that opened it.
public sealed class SignUpListClient : ISignUpListClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SignUpListClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<SignUpEntry>?> GetAsync(Guid slotId, ClaimsPrincipal viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var slot = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (slot is null) return null;

        if (!SignUpVisibility.MayView(slot, viewer)) return null;

        var tenantId = new TenantId(slot.TenantId);
        var bookings = await sp.GetRequiredService<IBookingAdminClient>()
            .GetSlotBookingsAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);

        var crm = sp.GetRequiredService<ICrmAdminClient>();
        var entries = new List<SignUpEntry>();

        foreach (var booking in bookings)
        {
            // Confirmed only. `BookingStatus` is Requested | Confirmed | Cancelled — there is NO
            // "Waitlisted" booking: the queue is a separate aggregate (`WaitlistEntry`), and no per-slot
            // read of it exists (#3111 follow-up). An earlier draft of this method branched on a
            // "Waitlisted" status string, which could never be true — a guard that cannot fail, written
            // while the spec described a section the data cannot yet fill.
            if (!string.Equals(booking.Status, nameof(BookingStatus.Confirmed), StringComparison.Ordinal))
                continue;

            var client = await crm.GetClientAsync(tenantId, booking.ClientId, cancellationToken).ConfigureAwait(false);
            if (client is null || client.IsErased) continue;

            entries.Add(new SignUpEntry(
                client.Id,
                $"{client.FirstName} {client.LastName}".Trim(),
                string.IsNullOrWhiteSpace(client.Phone) ? null : client.Phone,
                string.IsNullOrWhiteSpace(client.Email) ? null : client.Email,
                client.LinkedActorId is not null));
        }

        return entries;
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
    public static bool MayView(Guid slotTenantId, Guid? instructorActorId, ClaimsPrincipal viewer)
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
        return TenantIntegrationAdminEndpoints.TryGetTenantId(viewer, out var tenantId)
            && tenantId.Value == slotTenantId;
    }
}
