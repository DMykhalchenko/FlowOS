// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

// What the terminal's return page may say about one attempt. ReadAsPayee — the viewer is the practitioner the money is owed to, not a host of the studio.
public sealed record TerminalReturnView(string Status, bool IsRefund, bool ReadAsPayee);

public interface ITerminalReturnClient
{
    // Null — there is no such attempt, or it is not this person's money; the two are not told apart.
    Task<TerminalReturnView?> ReadAsync(TenantId? signedInStudio, Guid paymentId, PlatformActorId actor, CancellationToken cancellationToken);
}

// #11731 (INV-PAY-040) — the return address carries the attempt's id alone. A renter holds no claim of the hall studio the order sits in, so their own money is found by
// payee; the rest is found under the signed-in studio and told to its host.
public sealed class TerminalReturnClient : ITerminalReturnClient
{
    // A terminal link lives a day; the page is opened within minutes of the charge or refund it was made for.
    private static readonly TimeSpan PayeeLookBack = TimeSpan.FromDays(30);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;

    public TerminalReturnClient(IServiceScopeFactory scopeFactory, TimeProvider clock)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
    }

    public async Task<TerminalReturnView?> ReadAsync(TenantId? signedInStudio, Guid paymentId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var payments = sp.GetRequiredService<IPaymentRepository>();

        var now = _clock.GetUtcNow();
        var owed = await payments.GetByPayeeInWindowAsync(ConnectionOwner.Practitioner(actor), now - PayeeLookBack, now.AddDays(1), cancellationToken).ConfigureAwait(false);
        if (owed.FirstOrDefault(p => p.Id.Value == paymentId) is { } own)
            return View(own, asPayee: true);

        if (signedInStudio is not { } tenant)
            return null;

        var payment = await payments.FindAsync(new PaymentId(paymentId), tenant, cancellationToken).ConfigureAwait(false);
        if (payment is null)
            return null;

        // A practitioner's money is none of the studio's, and the practitioner's own was answered above.
        if (await PractitionerMoney.PayeeOfOrderAsync(sp.GetRequiredService<IOrderRepository>(), tenant, payment.OrderId, cancellationToken).ConfigureAwait(false) is not null)
            return null;

        return await sp.GetRequiredService<ITenantHostResolver>().IsHostOfTenantAsync(tenant, actor, cancellationToken).ConfigureAwait(false)
            ? View(payment, asPayee: false)
            : null;
    }

    private static TerminalReturnView View(Payment payment, bool asPayee) =>
        new(payment.Status.ToString(), payment.Kind is SettlementKind.Refund, asPayee);
}
