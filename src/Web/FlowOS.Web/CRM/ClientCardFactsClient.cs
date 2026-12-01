// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.CRM;

public interface IClientCardFactsClient
{
    Task<ClientCardFacts> GetAsync(TenantId tenantId, ClientDto client, PlatformActorId? viewer, CancellationToken cancellationToken);
}

// SCOPE-ISOLATED (ADR-0014), like ClientVisitsClient: the card loads beside other reads on the circuit's DbContext. Sequential on purpose — the scope shares one.
//
// Each fact is its own module's read, joined here by the client (the Web layer's job, #1904); each fails SMALL — a read that throws leaves its row off the
// card, never the card (the caller's catch is for the card, this one is for a row).
//
// «Наступне»: the soonest class AFTER NOW among the person's non-cancelled bookings in THIS studio. A venue-less booking has no studio and so no row here.
// «Оплати»: the latest money received. A person is billed under TWO identities (#4638 — the CRM client of the studio, or the platform account they booked with),
//   and the account's rows span every studio, so they are cut to this one by the payment's own tenant before anything is shown.
// «Навчання»: studio plans only (the subject of a studio plan is the CRM client), and hidden for a person with no account (D25-K6) — the plan is read by the
//   student in their own «Навчання», and a person who cannot sign in has no such place.
public sealed class ClientCardFactsClient : IClientCardFactsClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _time;
    private readonly IReleaseFlagGate _release;

    public ClientCardFactsClient(IServiceScopeFactory scopeFactory, TimeProvider time, IReleaseFlagGate release)
    {
        _scopeFactory = scopeFactory;
        _time = time;
        _release = release;
    }

    public async Task<ClientCardFacts> GetAsync(TenantId tenantId, ClientDto client, PlatformActorId? viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var next = await Safe(() => NextClassAsync(sp, tenantId, client, cancellationToken));
        var payment = await Safe(() => LastPaymentAsync(sp, tenantId, client, cancellationToken));
        var learning = client.LinkedActorId is null ? null : await Safe(() => LearningAsync(sp, tenantId, client, cancellationToken));
        var phone = client.LinkedActorId switch
        {
            null => (bool?)null,
            _ when viewer is null => false,
            { } linked => await SafeValue(async () => await IsSpaceHostAsync(sp, tenantId, viewer.Value, cancellationToken).ConfigureAwait(false)
                ? await SpacePhoneDisclosedAsync(sp, client, new PlatformActorId(linked)).ConfigureAwait(false)
                : await PhoneDisclosedAsync(sp, viewer.Value, new PlatformActorId(linked)).ConfigureAwait(false)),
        };
        return new ClientCardFacts(next, payment, learning, phone);
    }

    private async Task<ClientNextClass?> NextClassAsync(IServiceProvider sp, TenantId tenantId, ClientDto client, CancellationToken ct)
    {
        var slotIds = await sp.GetRequiredService<IBookingRepository>()
            .GetActiveSlotIdsByClientsAsync(tenantId, [new BookingClientId(client.Id)], ct).ConfigureAwait(false);
        if (!slotIds.TryGetValue(new BookingClientId(client.Id), out var slots) || slots.Count == 0)
            return null;

        var now = _time.GetUtcNow();
        var upcoming = (await sp.GetRequiredService<GetSlotsByIdsQueryHandler>()
                .HandleAsync(new GetSlotsByIdsQuery(tenantId, [.. slots.Select(s => s.Value)]), ct).ConfigureAwait(false))
            .Where(s => s.StartUtc > now && s.Status is not ("Cancelled" or "Draft"))
            .MinBy(s => s.StartUtc);
        if (upcoming is null)
            return null;

        string? hall = null;
        if (upcoming.HallId is { } hallId
            && (await sp.GetRequiredService<IHallNameLookup>().GetNamesAsync([hallId], ct).ConfigureAwait(false)).TryGetValue(hallId, out var name))
            hall = name;

        return new ClientNextClass(upcoming.StartUtc, upcoming.Title, hall);
    }

    private static async Task<ClientLastPayment?> LastPaymentAsync(IServiceProvider sp, TenantId tenantId, ClientDto client, CancellationToken ct)
    {
        var payments = sp.GetRequiredService<IPaymentRepository>();
        var rows = new List<Payment>(await payments.GetByClientAsync(PaymentClientId.ForCrmClient(client.Id), ct).ConfigureAwait(false));
        if (client.LinkedActorId is { } actor)
            rows.AddRange(await payments.GetByClientAsync(PaymentClientId.ForPlatformActor(new PlatformActorId(actor)), ct).ConfigureAwait(false));

        return rows
            .Where(p => p.TenantId == tenantId
                && p.Kind is SettlementKind.Charge or SettlementKind.Cash
                && p.Status is PaymentStatus.Completed or PaymentStatus.Accepted)
            .Select(p => new ClientLastPayment(p.AmountKopecks, p.AcceptedAt ?? p.CompletedAt ?? p.CreatedAt))
            .OrderByDescending(p => p.AtUtc)
            .FirstOrDefault();
    }

    private static async Task<ClientLearning?> LearningAsync(IServiceProvider sp, TenantId tenantId, ClientDto client, CancellationToken ct)
    {
        var owner = PlanOwner.Studio(tenantId);
        var enrollments = await sp.GetRequiredService<GetStudentEnrollmentsQueryHandler>()
            .HandleAsync(new GetStudentEnrollmentsQuery(owner, EnrollmentSubject.OfClient(client.Id)), ct).ConfigureAwait(false);

        // The plan the person is ON: an active enrolment first (the latest), then the latest finished one; a withdrawn one is not «Навчання» any more.
        var current = enrollments
            .Where(e => e.Status != nameof(EnrollmentStatus.Withdrawn))
            .OrderBy(e => e.Status == nameof(EnrollmentStatus.Active) ? 0 : 1)
            .ThenByDescending(e => e.EnrolledAt)
            .FirstOrDefault();
        if (current is null || current.TotalSteps == 0)
            return null;

        var path = await sp.GetRequiredService<ILearningPathRepository>()
            .FindAsync(new FlowOS.Modules.LearningPaths.Domain.ValueObjects.LearningPathId(current.LearningPathId), owner, ct).ConfigureAwait(false);
        if (path is null)
            return null;

        var done = current.Status == nameof(EnrollmentStatus.Completed);
        return new ClientLearning(path.Title, Math.Min(current.CompletedSteps + 1, current.TotalSteps), current.TotalSteps, done);
    }

    // DEC-032: the space whose client this is sees the name and the phone from ITS OWN record, whatever the student shared with teachers — DEC-391 changed the
    // rule for teachers only. So for the owner and the administrators the phone is «there» when the record holds one; the teacher-student edge below is the
    // rule of a teacher's card and stays there (#11044: the edge a space owner never has hid 18 of 21 phones on prod).
    private static Task<bool> IsSpaceHostAsync(IServiceProvider sp, TenantId tenantId, PlatformActorId viewer, CancellationToken ct) =>
        sp.GetRequiredService<ISpaceAuthority>().IsOwnerOrAdminAsync(viewer, tenantId, ct);

    // D52-V1 (flag on): a space reads what the student shares with spaces — the account's phone, or the record's copy of it — and ALWAYS the number the space typed itself, which is its own data
    // (DEC-032). So switching the share off takes away the account's number, never the space's own. Flag off: the record's phone, as #11044 left it. The viewer is already proved the space's
    // owner or administrator and the client its linked client, so nothing here widens beyond the person's own consent.
    private async Task<bool> SpacePhoneDisclosedAsync(IServiceProvider sp, ClientDto client, PlatformActorId student)
    {
        var recordHasPhone = !string.IsNullOrWhiteSpace(client.Phone);
        if (!_release.IsEnabled(ReleaseFlags.AccountSpaceContactSharing))
            return recordHasPhone;

        if (recordHasPhone && !client.PhoneFromAccount)
            return true;

        var permission = await sp.GetRequiredService<GetStudentContactForSpaceHandler>()
            .HandleAsync(new GetStudentContactForSpaceQuery(student), CancellationToken.None).ConfigureAwait(false);
        if (!permission.Phone)
            return false;

        if (recordHasPhone)
            return true;

        var account = await sp.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(student.Value.ToString()).ConfigureAwait(false);
        return !string.IsNullOrWhiteSpace(account?.PhoneNumber);
    }

    // «телефон розкрито»: the student shares the phone, the viewer holds an OPEN edge to them (and this edge's override leaves it on), and the account HAS a phone —
    // the same three conditions the student's own «Мої викладачі» sheet uses. Reading a permission is not a disclosure, so nothing is audited here (DEC-153 item 3
    // audits a read that RETURNS a contact). A viewer with no edge to the person sees «контакт не розкрито»: never a wider answer than the student gave.
    private static async Task<bool> PhoneDisclosedAsync(IServiceProvider sp, PlatformActorId viewer, PlatformActorId student)
    {
        var permission = await sp.GetRequiredService<GetStudentContactForTeacherHandler>()
            .HandleAsync(new GetStudentContactForTeacherQuery(viewer, student), CancellationToken.None).ConfigureAwait(false);
        if (!permission.Phone)
            return false;

        var account = await sp.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(student.Value.ToString()).ConfigureAwait(false);
        return !string.IsNullOrWhiteSpace(account?.PhoneNumber);
    }

    // A failed permission read is «не розкрито», never a thrown card and never a guessed «розкрито».
    private static async Task<bool?> SafeValue(Func<Task<bool>> read)
    {
        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task<T?> Safe<T>(Func<Task<T?>> read) where T : class
    {
        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }
}
