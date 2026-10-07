// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record IssuePlatformMessengerBindingCommand(PlatformActorId ActorId, MessengerSurface Surface);

public sealed record PlatformMessengerLink(string Code, string DeepLink);

// #7121 — the explicit «Підключити» action. Mints a fresh single-use code for one surface and hands back
// the m.me/ig.me link that carries it. Never called from a read: every mint revokes the previous pending
// one, so a link minted per page view would kill the link the person just opened (the studio client's
// behaviour, deliberately not repeated here).
//
// An already ACTIVE binding is left alone — the new code only replaces it when the person actually writes
// to the Page with it (PlatformMessengerInboundHandler supersedes then), so tapping «Підключити» and
// walking away does not disconnect anything.
public sealed class IssuePlatformMessengerBindingHandler
{
    private readonly IPlatformMessengerBindingRepository _bindings;
    private readonly PlatformMessengerOptions _options;
    private readonly TimeProvider _clock;

    public IssuePlatformMessengerBindingHandler(
        IPlatformMessengerBindingRepository bindings, PlatformMessengerOptions options, TimeProvider clock)
    {
        _bindings = bindings;
        _options = options;
        _clock = clock;
    }

    public async Task<PlatformMessengerLink> HandleAsync(
        IssuePlatformMessengerBindingCommand command, CancellationToken cancellationToken)
    {
        var pageId = _options.AccountIdFor(command.Surface)
            ?? throw new InvalidOperationException("messenger.platform_page.not_configured");

        var now = _clock.GetUtcNow();

        var live = await _bindings.FindLiveForActorAsync(command.ActorId, now, cancellationToken).ConfigureAwait(false);
        foreach (var stale in live.Where(b =>
                     b.Surface == command.Surface && b.Status == PlatformMessengerBindingStatus.Pending))
        {
            stale.Revoke("superseded", now);
        }

        var binding = PlatformMessengerBinding.Issue(
            command.ActorId, command.Surface, pageId, PlatformMessengerBinding.NewCode(), now);

        await _bindings.AddAsync(binding, cancellationToken).ConfigureAwait(false);
        await _bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new PlatformMessengerLink(binding.Code, _options.DeepLink(command.Surface, binding.Code)!);
    }
}
