using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Commands;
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
}

// THE CALLER THE TELEGRAM MODULE NEVER HAD (#2570).
//
// Everything below already existed and was reachable by nobody: `RevokeTelegramBindingHandler` was
// registered in DI and called from nowhere (one of the nineteen in #2559), and the aggregate's
// `Activate(clientId)` — the only transition that makes a binding able to RECEIVE anything — could not
// run, because the sole code path that created a binding passed `ClientId: null`. So every Telegram
// notification the product has ever raised failed with `RecipientNotResolved`.
//
// A person is not a Telegram concept on its own: they are reachable only via the CRM client they are
// linked to in this tenant (single-studio-first), which is why every operation here starts by resolving
// that client — the same composition PersonalNotificationsClient and StudentPaymentMethodsClient make.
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
        var clientId = await ResolveClientAsync(scope, tenant, actorId, cancellationToken).ConfigureAwait(false);
        if (clientId is null)
            return new TelegramConnectionDto(false, null);

        var bindings = scope.ServiceProvider.GetRequiredService<ITelegramIdentityBindingRepository>();
        var active = await bindings
            .FindActiveByClientIdAsync(tenant, clientId.Value, cancellationToken)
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
            .HandleAsync(new IssueTelegramLinkCodeCommand(tenant, clientId.Value), cancellationToken)
            .ConfigureAwait(false);

        return new TelegramConnectionDto(false, $"https://t.me/{botUsername}?start={code}");
    }

    public async Task<bool> DisconnectAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var tenant = new TenantId(tenantId);
        var clientId = await ResolveClientAsync(scope, tenant, actorId, cancellationToken).ConfigureAwait(false);
        if (clientId is null)
            return false;

        var bindings = scope.ServiceProvider.GetRequiredService<ITelegramIdentityBindingRepository>();
        var active = await bindings
            .FindActiveByClientIdAsync(tenant, clientId.Value, cancellationToken)
            .ConfigureAwait(false);

        if (active is null)
            return false;

        // The revoke handler, reached at last. Scoped by the caller's OWN client, so a person can only
        // disconnect their own Telegram — never another client's in the same studio.
        var revoke = scope.ServiceProvider.GetRequiredService<RevokeTelegramBindingHandler>();
        await revoke
            .HandleAsync(new RevokeTelegramBindingCommand(tenant, active.TelegramUserId, RevokedByOwner), cancellationToken)
            .ConfigureAwait(false);

        return true;
    }

    private static async Task<Guid?> ResolveClientAsync(
        AsyncServiceScope scope, TenantId tenant, Guid actorId, CancellationToken cancellationToken)
    {
        var clients = scope.ServiceProvider.GetRequiredService<IClientRepository>();
        var linked = await clients
            .FindByLinkedActorAsync(tenant, new PlatformActorId(actorId), cancellationToken)
            .ConfigureAwait(false);

        return linked?.Id.Value;
    }
}
