// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Telegram;

/// <param name="DeepLink">Null when the platform bot is not configured — there is no bot to send anyone
/// to, and a surface must be able to say so rather than render a dead link.</param>
public sealed record PlatformPhoneVerificationInvite(string? DeepLink);

public interface IPlatformTelegramVerificationClient
{
    /// <summary>Whether the platform bot exists at all on this stand. Every caller has to ask, because a
    /// stand without a token is the normal state, not a fault.</summary>
    bool IsAvailable { get; }

    /// <summary>Mints a fresh single-use code for this person and returns the deep link that spends it.</summary>
    Task<PlatformPhoneVerificationInvite> IssueAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>Whether this person currently holds an ACTIVE platform Telegram binding — independent of
    /// whether their phone number is confirmed: DEC-126 ruling 2 changes the key phone by SMS OTP and
    /// deliberately never touches this binding, so a stale one can outlive the number it originally
    /// vouched for. This is the fact <see cref="DisconnectAsync"/>'s availability depends on.</summary>
    Task<bool> HasActiveBindingAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>#5876 — the self-service escape this account never had: frees this Telegram account so a
    /// DIFFERENT actor's deep-link activation (refused while this binding stood, per DEC-132) can
    /// succeed, without a support conversation. Revokes this person's own active binding(s); returns false
    /// when there was nothing to disconnect.</summary>
    Task<bool> DisconnectAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

// #4823 — the WEB half of the flow: the person is signed in here, which is the only reason the bot can
// ever learn whose number it is being handed.
//
// Resolves its handlers from a FRESH DI child scope per operation (ADR-0014): constructor-injected they
// would come from the Blazor CIRCUIT's scope and race the shared DbContext with whatever else the page is
// loading (#2453).
internal sealed class PlatformTelegramVerificationClient : IPlatformTelegramVerificationClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PlatformTelegramBotOptions _options;
    private readonly TimeProvider _clock;

    public PlatformTelegramVerificationClient(
        IServiceScopeFactory scopeFactory,
        IOptions<PlatformTelegramBotOptions> options,
        TimeProvider clock)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _clock = clock;
    }

    public bool IsAvailable => _options.IsConfigured;

    public async Task<PlatformPhoneVerificationInvite> IssueAsync(
        PlatformActorId actorId, CancellationToken cancellationToken)
    {
        if (!IsAvailable)
            return new PlatformPhoneVerificationInvite(null);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var bindings = scope.ServiceProvider.GetRequiredService<IPlatformTelegramBindingRepository>();

        // A NEW code every time, rather than reusing an unspent one. The codes are short-lived and
        // single-use, and a person who asks again has almost always lost the first link — handing back
        // the same one would hand back a link that may already be seconds from expiring.
        var binding = PlatformTelegramBinding.Issue(actorId, PlatformTelegramBinding.NewCode(), _clock.GetUtcNow());

        await bindings.AddAsync(binding, cancellationToken).ConfigureAwait(false);
        await bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new PlatformPhoneVerificationInvite(
            $"https://t.me/{_options.BotUsername}?start={binding.Code}");
    }

    // 16 URL-safe characters from a cryptographic RNG. Possession of the code IS the claim that this
    // Telegram account belongs to that person, so it must not be guessable — the same standard
    // TelegramLinkCode's own issuing path holds itself to.

    public async Task<bool> HasActiveBindingAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var bindings = scope.ServiceProvider.GetRequiredService<IPlatformTelegramBindingRepository>();
        return await bindings.HasActiveBindingAsync(actorId, cancellationToken).ConfigureAwait(false);
    }

    // #5876 — PlatformTelegramBinding.Revoke is unconditional and idempotent (RevokedAtUtc ??= now), by design, the same way
    // DisconnectAsync's tenant-scoped twin (TelegramConnectClient) needs none either. The guard is the person's, not the binding's:
    // DEC-295 item 1 (#7538) — Telegram is one of the ways to sign in and any way but the last can be removed, so this refuses
    // `sign_in.last_way` when the binding is the only one the account has. A person with a confirmed number (the account key)
    // or any other way beside it is never refused.
    public async Task<bool> DisconnectAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var bindings = scope.ServiceProvider.GetRequiredService<IPlatformTelegramBindingRepository>();

        var active = await bindings.ListActiveByActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (active.Count == 0)
            return false;

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByIdAsync(actorId.Value.ToString()).ConfigureAwait(false);
        if (user is not null)
        {
            var ways = await SignInWaysReader.ReadAsync(userManager, user, bindings, cancellationToken).ConfigureAwait(false);
            ways.EnsureCanRemove(SignInWay.Telegram);
        }

        var now = _clock.GetUtcNow();
        foreach (var binding in active)
            binding.Revoke(now);

        await bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
