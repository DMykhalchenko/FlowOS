// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Access;
using FlowOS.Web.Admin;
using FlowOS.Web.Billing;
using FlowOS.Web.Booking;
using FlowOS.Web.Leasing;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Telegram;

namespace FlowOS.Web.Settings;

public interface ISpaceSettingsFactsClient
{
    // The owner-only facts (payments, the tariff) are read only for the owner: an administrator's tree does not show those rows (DEC-257).
    Task<SpaceSettingsFacts> GetAsync(TenantId tenant, PlatformActorId viewer, bool viewerIsOwner, CancellationToken cancellationToken);
}

// Composes the per-operation clients that already isolate their own scope (ADR-0014), so it constructor-injects no repository or DbContext. The reads run one after another — the settings page resolves serially so nothing
// races on the circuit's scope (#2453) — and each is read on its own, so one that fails costs its row its state and no more.
public sealed class SpaceSettingsFactsClient : ISpaceSettingsFactsClient
{
    private readonly IStudioSettingsClient _studio;
    private readonly IBookingAdminClient _booking;
    private readonly IMembershipAdminClient _memberships;
    private readonly ISpaceHallsClient _halls;
    private readonly IStudioInstructorClient _instructors;
    private readonly IPaymentProviderConnectionsClient _payments;
    private readonly ITelegramConnectClient _telegram;
    private readonly ISpaceAccessClient _access;
    private readonly ISubscriptionBillingClient _billing;
    private readonly ILogger<SpaceSettingsFactsClient> _logger;

    public SpaceSettingsFactsClient(
        IStudioSettingsClient studio, IBookingAdminClient booking, IMembershipAdminClient memberships, ISpaceHallsClient halls, IStudioInstructorClient instructors,
        IPaymentProviderConnectionsClient payments, ITelegramConnectClient telegram, ISpaceAccessClient access, ISubscriptionBillingClient billing, ILogger<SpaceSettingsFactsClient> logger)
    {
        _studio = studio;
        _booking = booking;
        _memberships = memberships;
        _halls = halls;
        _instructors = instructors;
        _payments = payments;
        _telegram = telegram;
        _access = access;
        _billing = billing;
        _logger = logger;
    }

    public async Task<SpaceSettingsFacts> GetAsync(TenantId tenant, PlatformActorId viewer, bool viewerIsOwner, CancellationToken cancellationToken)
    {
        var subject = PaymentsSubject.Studio(tenant.Value);
        return new SpaceSettingsFacts(
            Slug: await ReadAsync(nameof(SpaceSettingsFacts.Slug), () => _studio.GetSlugAsync(tenant, cancellationToken)),
            Disciplines: await ReadAsync(nameof(SpaceSettingsFacts.Disciplines), async () => (int?)(await _studio.GetDisciplinesWelcomedAsync(tenant, cancellationToken)).Count),
            CancellationHours: await ReadAsync(nameof(SpaceSettingsFacts.CancellationHours), async () => (int?)(int)(await _booking.GetCancellationWindowAsync(tenant, cancellationToken)).TotalHours),
            MembershipPlans: await ReadAsync(nameof(SpaceSettingsFacts.MembershipPlans), async () => (int?)(await _memberships.GetPlansAsync(tenant, true, cancellationToken)).Count),
            Halls: await ReadAsync(nameof(SpaceSettingsFacts.Halls), async () => (int?)await _halls.CountHallsAsync(tenant, cancellationToken)),
            Leaders: await ReadAsync(nameof(SpaceSettingsFacts.Leaders), async () => (int?)(await _instructors.GetLeadersAsync(tenant, cancellationToken)).Count),
            ShopIsPro: await ReadAsync(nameof(SpaceSettingsFacts.ShopIsPro), async () => (bool?)await _payments.IsProAsync(subject, cancellationToken)),
            PaymentsConnected: viewerIsOwner ? await ReadAsync(nameof(SpaceSettingsFacts.PaymentsConnected), async () => (bool?)((await _payments.GetConnectionsAsync(subject, cancellationToken)).Count > 0)) : null,
            TelegramConnected: await ReadAsync(nameof(SpaceSettingsFacts.TelegramConnected), async () => (bool?)(await _telegram.GetAsync(tenant.Value, viewer.Value, cancellationToken)).IsConnected),
            Administrators: await ReadAsync(nameof(SpaceSettingsFacts.Administrators), async () => (int?)(await _access.GetAsync(tenant, viewer, cancellationToken)).Administrators.Count),
            Tariff: viewerIsOwner ? await ReadAsync(nameof(SpaceSettingsFacts.Tariff), async () => Tariff(await _billing.GetForTenantAsync(tenant, cancellationToken))) : null);
    }

    private static SpaceTariffFact? Tariff(SubscriptionBillingView view) => view.State switch
    {
        SubscriptionViewState.Free => new SpaceTariffFact(SpaceTariffKind.Free, null),
        SubscriptionViewState.Trialing when view.GrantsPro => new SpaceTariffFact(SpaceTariffKind.Trial, view.TrialEndsAt),
        SubscriptionViewState.Active when view.GrantsPro => new SpaceTariffFact(SpaceTariffKind.Pro, view.CurrentPeriodEndsAt),
        _ => null,
    };

    private async Task<T?> ReadAsync<T>(string fact, Func<Task<T?>> read)
    {
        try
        {
            return await read();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Settings state {Fact} could not be read; its row shows none", fact);
            return default;
        }
    }
}
