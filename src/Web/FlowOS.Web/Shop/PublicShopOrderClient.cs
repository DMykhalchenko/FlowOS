// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Booking;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Identity;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;
using ShopOrder = FlowOS.Modules.Shop.Domain.Aggregates.Order;
using ShopOrderStatus = FlowOS.Modules.Shop.Domain.Aggregates.OrderStatus;

namespace FlowOS.Web.Shop;

// ADR-0014 — every operation resolves from its own child scope. The client itself lives as long as the circuit, which is what makes the
// proved phone below server memory: a browser can neither supply nor read it.
public sealed class PublicShopOrderClient(
    IServiceScopeFactory scopeFactory,
    IPublicShopClient shelf,
    PublicBookingPhoneStandingRateLimiter standingRateLimiter,
    PublicBookingCircuitClientIp clientIp,
    ILogger<PublicShopOrderClient> logger,
    TimeProvider clock) : IPublicShopOrderClient
{
    public const string NameRequired = "booking.guest_name_required";
    public const string PhoneInvalid = "account.phone_key_invalid";
    public const string CodeRequired = "otp_code_required";
    public const string RateLimited = "guest_rate_limited";
    public const string Unexpected = "guest_unexpected_error";

    internal static readonly TimeSpan ProofLifetime = TimeSpan.FromMinutes(15);

    private (string Phone, DateTimeOffset ExpiresAt)? _proved;

    public async Task<ShopOrderTerms?> GetTermsAsync(string slug, PlatformActorId? person, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (await sp.GetRequiredService<ITenantRepository>().FindBySlugAsync(slug, cancellationToken).ConfigureAwait(false) is not { } space)
            return null;

        if (person is not { } actor)
            return new ShopOrderTerms(space.StreetAddress, null, null);

        // The same source the space's client is made from, so the sheet shows what the space will really see.
        var link = await sp.GetRequiredService<ILinkedClientCommandLookup>()
            .ForAsync(space.Id, actor, ClientOrigin.Shop, cancellationToken).ConfigureAwait(false);
        return new ShopOrderTerms(space.StreetAddress, link.DisplayName, link.Phone);
    }

    public async Task<ShopOrderCodeResult> SendCodeAsync(
        ShopOrderChoice choice, string? fullName, string? phone, CancellationToken cancellationToken)
    {
        if (!PublicBookingGuestName.TrySplit(fullName, out _, out _))
            return new ShopOrderCodeResult(null, NameRequired);
        if (!AccountPhoneKey.TryCreate(phone ?? string.Empty, out var phoneKey))
            return new ShopOrderCodeResult(null, PhoneInvalid);

        // The per-IP counter every door that asks about a number spends (#6246): the shop must not be the cheaper way to ask.
        if (!standingRateLimiter.TryAcquire(clientIp.Value ?? "unknown"))
            return new ShopOrderCodeResult(phoneKey.Value, RateLimited);

        try
        {
            if (await RefusalForAsync(choice, cancellationToken).ConfigureAwait(false) is { } refused)
                return new ShopOrderCodeResult(phoneKey.Value, refused.Refusal, refused.Current);

            await using var scope = scopeFactory.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
            await PublicBookingPhoneOtpChannel.SendAsync(
                phoneKey,
                sp.GetRequiredService<SendPhoneVerificationCodeHandler>(),
                users,
                sp.GetRequiredService<IPlatformTelegramBindingRepository>(),
                sp.GetRequiredService<IPlatformTelegramBotSender>(),
                cancellationToken).ConfigureAwait(false);
            return new ShopOrderCodeResult(phoneKey.Value);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return new ShopOrderCodeResult(phoneKey.Value, ex.Message, RetryAfterSeconds: (ex as PhoneOtpRefusedException)?.RetryAfterSeconds);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A provider timeout must not take the circuit down with the sheet open (#6221).
            logger.LogError(ex, "Public shop: sending the code failed");
            return new ShopOrderCodeResult(phoneKey.Value, Unexpected);
        }
    }

    public async Task<ShopOrderResult> PlaceAsGuestAsync(
        ShopOrderChoice choice, string? fullName, string? phone, string? code, CancellationToken cancellationToken)
    {
        if (!PublicBookingGuestName.TrySplit(fullName, out var firstName, out var lastName))
            return new ShopOrderResult(null, NameRequired);
        if (!AccountPhoneKey.TryCreate(phone ?? string.Empty, out var phoneKey))
            return new ShopOrderResult(null, PhoneInvalid);

        return await GuardedAsync(async () =>
        {
            // Asked before the code is spent, and again by the domain at the write.
            if (await RefusalForAsync(choice, cancellationToken).ConfigureAwait(false) is { } refused)
                return refused;

            await using var scope = scopeFactory.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
            if (!IsProved(phoneKey))
            {
                if (string.IsNullOrWhiteSpace(code))
                    return new ShopOrderResult(null, CodeRequired);

                await sp.GetRequiredService<VerifyPhoneVerificationCodeHandler>().HandleAsync(
                    new VerifyPhoneVerificationCodeCommand(phoneKey.Value, code.Trim(), PhoneOtpPurpose.UnauthenticatedBooking),
                    cancellationToken).ConfigureAwait(false);
                _proved = (phoneKey.Value, clock.GetUtcNow() + ProofLifetime);
            }

            // DEC-365: whose the number is, is read only after the code proved it, and a number another sign-in holds is not told: the order
            // then lands on an unlinked client of the space, which is all a guest is.
            var standing = await PublicBookingPhoneStandingLookup.ResolveAsync(users, phoneKey, cancellationToken).ConfigureAwait(false);
            var result = await PlaceAsync(choice, async (services, tenant) =>
            {
                // One account keyed by the number: the order is that account's own, on the code alone (the widget's rule, 2026-10-10).
                if (standing == PublicBookingPhoneStanding.SignIn
                    && await users.FindByNameAsync(phoneKey.Value).ConfigureAwait(false) is { } account)
                    return await LinkedClientAsync(services, tenant, PlatformActorId.From(account.Id), cancellationToken).ConfigureAwait(false);

                return (await services.GetRequiredService<ResolveOrCreateUnlinkedClientHandler>().HandleAsync(
                    new ResolveOrCreateUnlinkedClientCommand(tenant, firstName, lastName, phoneKey.Value, null, GdprConsentGiven: true),
                    cancellationToken).ConfigureAwait(false)).Value;
            }, cancellationToken).ConfigureAwait(false);

            // One proof, one order: a second press must not place a second one.
            if (result.Placed is not null)
                _proved = null;
            return result;
        }, choice, cancellationToken).ConfigureAwait(false);
    }

    public Task<ShopOrderResult> PlaceAsPersonAsync(ShopOrderChoice choice, PlatformActorId person, CancellationToken cancellationToken) =>
        GuardedAsync(async () =>
            // What is left and the price are asked of a new order only: one already placed has taken its share of them.
            (await IsPlacedAsync(choice, cancellationToken).ConfigureAwait(false) ? null : await RefusalForAsync(choice, cancellationToken).ConfigureAwait(false))
            ?? await PlaceAsync(
                choice, (services, tenant) => LinkedClientAsync(services, tenant, person, cancellationToken), cancellationToken).ConfigureAwait(false),
            choice, cancellationToken);

    private async Task<bool> IsPlacedAsync(ShopOrderChoice choice, CancellationToken cancellationToken)
    {
        if (choice.Order is not { } named)
            return false;

        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        return await sp.GetRequiredService<ITenantRepository>().FindBySlugAsync(choice.Slug, cancellationToken).ConfigureAwait(false) is { } space
            && await sp.GetRequiredService<IOrderRepository>().FindAsync(new OrderId(named), space.Id, cancellationToken).ConfigureAwait(false) is not null;
    }

    private bool IsProved(AccountPhoneKey phone) =>
        _proved is { } proved && proved.Phone == phone.Value && proved.ExpiresAt > clock.GetUtcNow();

    private async Task<ShopOrderResult> PlaceAsync(
        ShopOrderChoice choice, Func<IServiceProvider, TenantId, Task<Guid>> resolveClient, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var space = await sp.GetRequiredService<ITenantRepository>().FindBySlugAsync(choice.Slug, cancellationToken).ConfigureAwait(false);
        if (space is not { Status: TenantStatus.Active })
            return new ShopOrderResult(null, DomainErrorCodes.Shop.ProductUnavailable);

        var client = await resolveClient(sp, space.Id).ConfigureAwait(false);
        var order = await sp.GetRequiredService<PlaceOrderHandler>().HandleAsync(
            new PlaceOrderCommand(space.Id, new ShopClientId(client), [new OrderItemRequest(choice.ProductId, choice.Quantity)],
                choice.Order is { } named ? new OrderId(named) : null),
            cancellationToken).ConfigureAwait(false);

        // #14039 — sent again after a lost answer, the order may have been cancelled since: it is not told as accepted.
        if (order.Status == nameof(ShopOrderStatus.Cancelled))
            return new ShopOrderResult(null, DomainErrorCodes.Shop.OrderNotFound);

        var line = order.LineItems[0];
        return new ShopOrderResult(new ShopOrderPlaced(line.ProductName, line.Quantity, order.TotalKopecks, order.PlacedAt + ShopOrder.PaymentWindow));
    }

    private static async Task<Guid> LinkedClientAsync(
        IServiceProvider sp, TenantId tenant, PlatformActorId person, CancellationToken cancellationToken)
    {
        var link = await sp.GetRequiredService<ILinkedClientCommandLookup>()
            .ForAsync(tenant, person, ClientOrigin.Shop, cancellationToken).ConfigureAwait(false);
        return (await sp.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(link, cancellationToken).ConfigureAwait(false)).Value;
    }

    // What the shelf itself shows decides what can be ordered: one reading of «on sale» for the page and for the order.
    private async Task<ShopOrderResult?> RefusalForAsync(ShopOrderChoice choice, CancellationToken cancellationToken)
    {
        if (choice.Quantity <= 0)
            return new ShopOrderResult(null, DomainErrorCodes.Shop.OrderQtyInvalid);

        var current = await CurrentAsync(choice, cancellationToken).ConfigureAwait(false);
        if (current is null)
            return new ShopOrderResult(null, DomainErrorCodes.Shop.ProductUnavailable);
        if (current.PriceKopecks != choice.ShownPriceKopecks)
            return new ShopOrderResult(null, DomainErrorCodes.Shop.ConcurrentChange, current);
        return current.StockCount < choice.Quantity
            ? new ShopOrderResult(null, DomainErrorCodes.Shop.ProductOutOfStock, current)
            : null;
    }

    private async Task<ProductDto?> CurrentAsync(ShopOrderChoice choice, CancellationToken cancellationToken) =>
        (await shelf.GetPublicProductsAsync(choice.Slug, cancellationToken).ConfigureAwait(false)).Products
            .FirstOrDefault(p => p.Id == choice.ProductId);

    private async Task<ShopOrderResult> GuardedAsync(
        Func<Task<ShopOrderResult>> place, ShopOrderChoice choice, CancellationToken cancellationToken)
    {
        try
        {
            return await place().ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // A race lost at the write: the sheet is redrawn from what is left now.
            var current = ex.Message.StartsWith("shop.", StringComparison.Ordinal)
                ? await CurrentAsync(choice, cancellationToken).ConfigureAwait(false)
                : null;
            return new ShopOrderResult(null, ex.Message, current, (ex as PhoneOtpRefusedException)?.AttemptsLeft);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Public shop: placing the order failed");
            return new ShopOrderResult(null, Unexpected);
        }
    }
}
