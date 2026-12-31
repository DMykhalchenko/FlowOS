// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

public sealed class StudentPaymentHistoryClient : IStudentPaymentHistoryClient
{
    // The board shows two months and «Показати раніше» for the rest.
    internal const int MonthsPerPage = 2;

    private readonly IServiceScopeFactory _scopeFactory;

    // ADR-0014 — resolved per operation from a child scope, like StudentBookingClient: a circuit-wide DbContext would race the other components on screen.
    public StudentPaymentHistoryClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<StudentPaymentHistoryPage> GetAsync(PlatformActorId person, DateOnly? beforeMonth, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var studioTime = sp.GetRequiredService<StudioTime>();
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();

        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(person, cancellationToken).ConfigureAwait(false);
        var payments = await sp.GetRequiredService<GetPersonPaymentsQueryHandler>()
            .HandleAsync(new GetPersonPaymentsQuery(person, clients.Select(c => c.Id.Value).ToList()), cancellationToken).ConfigureAwait(false);

        var rows = new List<StudentPaymentRowDto>(payments.Count);
        var gifts = await GiftsAsync(sp, person, payments, cancellationToken).ConfigureAwait(false);
        var bought = await PurchasedAsync(sp, clients.Select(c => new MembershipClientId(c.Id.Value)).ToList(), payments, cancellationToken).ConfigureAwait(false);
        var receipts = sp.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.PaymentsProviderReceipt);
        var studioNames = new Dictionary<Guid, string>();
        var teacherNames = await TeacherNamesAsync(sp, payments, cancellationToken).ConfigureAwait(false);
        foreach (var p in payments)
        {
            var isTeacher = p.PayeeKind is ConnectionOwnerKind.Practitioner;
            var payeeName = isTeacher
                ? teacherNames.GetValueOrDefault(p.PayeeId, string.Empty)
                : await StudioNameAsync(sp, studioNames, p.PayeeId, cancellationToken).ConfigureAwait(false);
            rows.Add(new StudentPaymentRowDto(
                StudentPaymentRowKind.Payment, p.PaymentId, p.AtUtc, p.Description, p.TenantId, payeeName, isTeacher,
                isTeacher ? p.PayeeId : null, p.Provider?.ToString(), p.AcceptedMethod, p.AmountKopecks, p.Status, p.RefundedAtUtc, p.RefundReason, p.OrderId, MembershipId: null, p.CardLastDigits,
                await GiftRowAsync(sp, gifts, p, cancellationToken).ConfigureAwait(false),
                PurchaseRow(bought, p),
                receipts && HasReceipt(p) ? PaymentReceiptEndpoints.PathOf(p.TenantId, p.PaymentId) : null));
        }

        // A class that was drawn from a membership: the booking says which membership covered it, and the visit is taken when the class is over, so only a class that has ended counts.
        var history = await sp.GetRequiredService<IStudentBookingClient>().GetBookingHistoryAsync(person, cancellationToken).ConfigureAwait(false);
        foreach (var b in history.Where(b => b.MembershipId is not null && b.Status == "Confirmed" && b.EndUtc > DateTimeOffset.MinValue && b.EndUtc <= now))
        {
            rows.Add(new StudentPaymentRowDto(
                StudentPaymentRowKind.MembershipUse, b.BookingId, b.StartUtc, b.SlotTitle, b.TenantId, b.TenantName, PayeeIsTeacher: false, PayeeActorId: null,
                Provider: null, AcceptedMethod: null, AmountKopecks: 0, Status: null, RefundedAtUtc: null, RefundReason: null, OrderId: null, b.MembershipId));
        }

        var debts = beforeMonth is null
            ? await DebtsAsync(sp, person, cancellationToken).ConfigureAwait(false)
            : [];
        return Page(rows, beforeMonth, studioTime, debts);
    }

    // #11064 (D52-X1, boards MyPaymentDetail, …RefundReceipt) — only a card payment settled through monobank acquiring has a receipt, a refunded one too.
    private static bool HasReceipt(PersonPaymentDto payment) => payment is { AcceptedMethod: null, Provider: PaymentProvider.Monobank };

    // Which of these payments bought a gift of this person's. Nothing is asked of Memberships when no payment is for a membership.
    private static async Task<Dictionary<Guid, BuyerGiftSummary>> GiftsAsync(IServiceProvider sp, PlatformActorId person, IReadOnlyList<PersonPaymentDto> payments, CancellationToken cancellationToken)
    {
        var purchaseIds = payments
            .Select(p => MembershipPurchaseOrderId.TryParsePurchaseId(p.OrderRef, out var id) ? new MembershipPurchaseId(id) : (MembershipPurchaseId?)null)
            .OfType<MembershipPurchaseId>()
            .Distinct()
            .ToList();
        if (purchaseIds.Count == 0)
            return [];

        var gifts = await sp.GetRequiredService<GetBuyerGiftsQueryHandler>()
            .HandleAsync(new GetBuyerGiftsQuery(person, purchaseIds), cancellationToken).ConfigureAwait(false);
        return gifts.ToDictionary(g => g.PurchaseId);
    }

    // #13380 — asked space by space, and only for the spaces where one of these payments bought a membership.
    private static async Task<Dictionary<Guid, PurchasedMembershipDto>> PurchasedAsync(IServiceProvider sp, IReadOnlyList<MembershipClientId> clientIds, IReadOnlyList<PersonPaymentDto> payments, CancellationToken cancellationToken)
    {
        var bySpace = payments
            .Select(p => (p.TenantId, Purchase: MembershipPurchaseOrderId.TryParsePurchaseId(p.OrderRef, out var id) ? id : (Guid?)null))
            .Where(p => p.Purchase is not null)
            .GroupBy(p => p.TenantId);
        var bought = new Dictionary<Guid, PurchasedMembershipDto>();
        foreach (var space in bySpace)
        {
            var query = new GetPurchasedMembershipsQuery(new TenantId(space.Key), clientIds, space.Select(p => new MembershipPurchaseId(p.Purchase!.Value)).Distinct().ToList());
            foreach (var row in await sp.GetRequiredService<GetPurchasedMembershipsQueryHandler>().HandleAsync(query, cancellationToken).ConfigureAwait(false))
                bought[row.PurchaseId] = row;
        }

        return bought;
    }

    private static StudentPaymentPurchase? PurchaseRow(Dictionary<Guid, PurchasedMembershipDto> bought, PersonPaymentDto payment) =>
        MembershipPurchaseOrderId.TryParsePurchaseId(payment.OrderRef, out var id) && bought.TryGetValue(id, out var row)
            ? new StudentPaymentPurchase(row.PlanName, row.VisitCount, row.IsUnlimited, row.ValidUntil)
            : null;

    private static async Task<StudentPaymentGift?> GiftRowAsync(IServiceProvider sp, Dictionary<Guid, BuyerGiftSummary> gifts, PersonPaymentDto payment, CancellationToken cancellationToken)
    {
        if (!MembershipPurchaseOrderId.TryParsePurchaseId(payment.OrderRef, out var purchaseId) || !gifts.TryGetValue(purchaseId, out var gift))
            return null;

        // A second payment of one purchase is owed back; it is not the gift, whose link only the payment that stands opens.
        string? href = null;
        if (gift.CanBeActivated && payment.Status == PersonPaymentStatus.Paid)
        {
            var space = await sp.GetRequiredService<ITenantRepository>().FindAsync(gift.TenantId, cancellationToken).ConfigureAwait(false);
            href = space is null ? null : $"/s/{space.Slug}/buy/{gift.PlanId}?purchase={gift.PurchaseId}";
        }

        return new StudentPaymentGift(gift.RecipientName, gift.PlanName, gift.VisitCount, gift.IsUnlimited, href);
    }

    // The same reading as the feed's «Потребує дії» (#8215): a booking the person holds for a class that is not over, whose order still has something outstanding. A booking drawn from a
    // membership owes nothing, and a class that is already over is the space's to chase (its own action item), not a debt the student pays from here.
    private static async Task<IReadOnlyList<StudentDebtRowDto>> DebtsAsync(IServiceProvider sp, PlatformActorId person, CancellationToken cancellationToken)
    {
        var upcoming = await sp.GetRequiredService<IStudentBookingClient>().GetUpcomingBookingsAsync(person, cancellationToken).ConfigureAwait(false);
        if (upcoming.Count == 0)
            return [];
        var read = await sp.GetRequiredService<IBookingPaymentMarkClient>()
            .ReadManyAsync([.. upcoming.Select(b => (new TenantId(b.TenantId), b.BookingId, b.MembershipId.HasValue))], cancellationToken).ConfigureAwait(false);
        return upcoming
            .Where(b => read.Marks.GetValueOrDefault(b.BookingId) == BookingPaymentMark.AwaitingPayment && read.Dues.TryGetValue(b.BookingId, out var due) && due.OutstandingKopecks > 0)
            .Select(b => new StudentDebtRowDto(b.SlotId, b.BookingId, b.SlotTitle, b.TenantName, read.Dues[b.BookingId].OutstandingKopecks, b.StartUtc))
            .OrderBy(d => d.StartUtc)
            .ToList();
    }

    // Whole months, newest first; a month with no row does not appear. «Before» is exclusive: the next page starts at the month before the last one shown.
    internal static StudentPaymentHistoryPage Page(IEnumerable<StudentPaymentRowDto> rows, DateOnly? beforeMonth, StudioTime studioTime, IReadOnlyList<StudentDebtRowDto> debts)
    {
        var byMonth = rows
            .OrderByDescending(r => r.AtUtc).ThenBy(r => r.Id)
            .GroupBy(r => MonthOf(studioTime.ToDisplay(r.AtUtc)))
            .Where(g => beforeMonth is null || g.Key < beforeMonth.Value)
            .OrderByDescending(g => g.Key)
            .ToList();

        var page = byMonth.Take(MonthsPerPage).Select(g => new StudentPaymentMonth(g.Key, g.ToList())).ToList();
        var earlier = byMonth.Count > MonthsPerPage ? page[^1].Month : (DateOnly?)null;
        return new StudentPaymentHistoryPage(page, earlier, debts);
    }

    private static DateOnly MonthOf(DateTimeOffset local) => new(local.Year, local.Month, 1);

    private static async Task<string> StudioNameAsync(IServiceProvider sp, Dictionary<Guid, string> cache, Guid tenantId, CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(tenantId, out var name))
            return name;
        var tenant = await sp.GetRequiredService<ITenantRepository>().FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
        return cache[tenantId] = tenant?.Name ?? string.Empty;
    }

    private static async Task<Dictionary<Guid, string>> TeacherNamesAsync(IServiceProvider sp, IReadOnlyList<PersonPaymentDto> payments, CancellationToken cancellationToken)
    {
        var teacherIds = payments.Where(p => p.PayeeKind is ConnectionOwnerKind.Practitioner).Select(p => p.PayeeId).Distinct().Select(PlatformActorId.From).ToList();
        if (teacherIds.Count == 0)
            return [];
        var profiles = await sp.GetRequiredService<GetPractitionersByActorIdsHandler>()
            .HandleAsync(new GetPractitionersByActorIdsQuery(teacherIds), cancellationToken).ConfigureAwait(false);
        return profiles.ToDictionary(p => p.ActorId, p => p.DisplayName);
    }
}
