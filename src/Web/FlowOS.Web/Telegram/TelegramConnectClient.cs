// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;

namespace FlowOS.Web.Telegram;

/// Whether this person's Telegram is connected, and the deep link that would connect it.
/// <param name="DeepLink">Null when the studio has no working bot — there is nothing to connect TO.</param>
public sealed record TelegramConnectionDto(bool IsConnected, string? DeepLink);

public interface ITelegramConnectClient
{
    Task<TelegramConnectionDto> GetAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    /// Disconnects. Returns false when there was nothing to disconnect.
    Task<bool> DisconnectAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    /// #4514 — the reverse of the Connect deep-link: adopts the Pending binding named by a code the
    /// bot's own /start reply carried. Throws the domain's dot-namespaced rejection straight through
    /// (unknown/expired/already-used/cross-tenant code) — same contract as DisconnectAsync above.
    Task AdoptAsync(Guid tenantId, Guid actorId, string code, CancellationToken cancellationToken);

    /// #5319 — whether this person's PLATFORM Telegram binding (DEC-101/ADR-0005, the phone-door
    /// verification flow, DEC-122 (channel order reversed by DEC-152)) is active. Deliberately takes no <c>tenantId</c>: this is
    /// <see cref="FlowOS.BuildingBlocks.Domain.Platform.IPlatformOwned"/> data, asked for the one case
    /// where no tenant has been resolved at all — never a substitute for <see cref="GetAsync"/>, which
    /// answers the tenant-scoped delivery question this does not.
    Task<bool> HasActivePlatformBindingAsync(Guid actorId, CancellationToken cancellationToken);
}

// THE CALLER THE TELEGRAM MODULE NEVER HAD (#2570).
//
// Everything below already existed and was reachable by nobody: `RevokeTelegramBindingHandler` was
// registered in DI and called from nowhere (one of the nineteen in #2559), and the aggregate's
// `Activate(clientId)` — the only transition that makes a binding able to RECEIVE anything — could not
// run, because the sole code path that created a binding passed `ClientId: null`. So every Telegram
// notification the product has ever raised failed with `RecipientNotResolved`.
//
// It used to say, here: «a person is not a Telegram concept on its own: they are reachable only via the
// CRM client they are linked to in this tenant» — and every operation began by resolving that client.
//
// That sentence was the bug (#2671). A CRM client is the identity a studio holds for its CUSTOMERS, so a
// teacher or a host — who is nobody's customer — resolved to null here, and this screen told them «not
// connected» while offering no link to connect WITH: the one branch that mints a deep link was below the
// null-check they could never get past. Not «they had no preferences»: they could not be reached at all,
// by design, by this method.
//
// A person is now addressed as a person (ADR-0016). The actor is what the caller already had — so the
// CRM hop, and the studio-customer assumption baked into it, are simply gone.
//
// Each operation resolves its handlers from a FRESH DI child scope (ADR-0014): constructor-injected they
// would come from the CIRCUIT's scope and race the shared DbContext with whatever else the page is
// loading (#2453).
public sealed class TelegramConnectClient : ITelegramConnectClient
{
    private const string RevokedByOwner = "revoked_by_person";

    private readonly IServiceScopeFactory _scopeFactory;

    public TelegramConnectClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<TelegramConnectionDto> GetAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var tenant = new TenantId(tenantId);
        var actor = new PlatformActorId(actorId);

        var bindings = scope.ServiceProvider.GetRequiredService<ITelegramIdentityBindingRepository>();
        var active = await bindings
            .FindActiveByActorIdAsync(tenant, actor, cancellationToken)
            .ConfigureAwait(false);

        if (active is not null)
            return new TelegramConnectionDto(true, null);

        // Not connected — so mint the one-time code and hand back the link that carries it. The code is
        // issued per view of the settings row, and dies the moment it is used (#2570, owner ruling).
        var botIdentity = scope.ServiceProvider.GetRequiredService<ITelegramBotIdentityProvider>();
        var botUsername = await botIdentity.GetBotUsernameAsync(tenant, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(botUsername))
            return new TelegramConnectionDto(false, null);

        var issue = scope.ServiceProvider.GetRequiredService<IssueTelegramLinkCodeHandler>();
        var code = await issue
            .HandleAsync(new IssueTelegramLinkCodeCommand(tenant, actor), cancellationToken)
            .ConfigureAwait(false);

        return new TelegramConnectionDto(false, $"https://t.me/{botUsername}?start={code}");
    }

    public async Task<bool> DisconnectAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var tenant = new TenantId(tenantId);

        var bindings = scope.ServiceProvider.GetRequiredService<ITelegramIdentityBindingRepository>();
        var active = await bindings
            .FindActiveByActorIdAsync(tenant, new PlatformActorId(actorId), cancellationToken)
            .ConfigureAwait(false);

        if (active is null)
            return false;

        // The revoke handler, reached at last. Scoped by the caller's OWN actor, so a person can only
        // disconnect their own Telegram — never another person's in the same studio.
        var revoke = scope.ServiceProvider.GetRequiredService<RevokeTelegramBindingHandler>();
        await revoke
            .HandleAsync(new RevokeTelegramBindingCommand(tenant, active.TelegramUserId, RevokedByOwner), cancellationToken)
            .ConfigureAwait(false);

        return true;
    }

    // #4514 — the code names an exact Pending binding by TelegramUserId; AdoptTelegramBindingHandler
    // resolves it and calls BindTelegramIdentityHandler with the caller's OWN actor, so a person can only
    // adopt into their own account. Refusals (unknown/expired/already-used/wrong-tenant code, or a
    // binding that is already Active) throw straight through, same as DisconnectAsync's revoke handler —
    // the caller supplies its own DomainAction.TryAsync net.
    public async Task AdoptAsync(Guid tenantId, Guid actorId, string code, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var adopt = scope.ServiceProvider.GetRequiredService<AdoptTelegramBindingHandler>();
        await adopt
            .HandleAsync(
                new AdoptTelegramBindingCommand(new TenantId(tenantId), code, new PlatformActorId(actorId)),
                cancellationToken)
            .ConfigureAwait(false);
    }

    // #5319 — the platform-owned twin of GetAsync's tenant-scoped lookup above, asked only when no tenant
    // was resolved at all (NotificationsSettingsBody). Reads the same repository PlatformTelegramVerificationClient
    // writes to and PhoneDoorChannel reads from, so this answers "did the phone-door flow already verify this
    // person's Telegram" with the one repository that actually knows.
    public async Task<bool> HasActivePlatformBindingAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var bindings = scope.ServiceProvider.GetRequiredService<IPlatformTelegramBindingRepository>();
        return await bindings
            .HasActiveBindingAsync(new PlatformActorId(actorId), cancellationToken)
            .ConfigureAwait(false);
    }
}
