// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Commands;

/// <param name="RefCode">The <c>ref</c> of an m.me/ig.me link, when the event carries one.</param>
/// <param name="IsMessage">A real message (opens the 24 h window), as opposed to a bare referral/postback.</param>
public sealed record PlatformMessengerInboundCommand(
    MessengerSurface Surface, MetaPageId PageId, string PageScopedUserId, string? RefCode, bool IsMessage);

public enum PlatformMessengerInboundResult
{
    /// <summary>Nothing to do: an unknown PSID with no code, or a code FlowOS did not issue.</summary>
    Ignored,
    Activated,
    MessageRecorded,
    /// <summary>The code could not be honoured (expired, wrong Page, already used) or the PSID belongs to
    /// another person. Nothing was bound.</summary>
    Rejected,
}

// #7121 — what an inbound event on the PLATFORM Page does (the webhook processor routes here before it
// tries the studio-Page path). No tenant is resolved: there is none.
public sealed class PlatformMessengerInboundHandler
{
    private readonly IPlatformMessengerBindingRepository _bindings;
    private readonly TimeProvider _clock;

    public PlatformMessengerInboundHandler(IPlatformMessengerBindingRepository bindings, TimeProvider clock)
    {
        _bindings = bindings;
        _clock = clock;
    }

    public async Task<PlatformMessengerInboundResult> HandleAsync(
        PlatformMessengerInboundCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        if (command.RefCode is not { Length: > 0 } code)
            return await RecordMessageAsync(command, now, cancellationToken).ConfigureAwait(false);

        // A ref FlowOS did not issue (a studio code, a stale or unrelated campaign ref) says nothing about
        // WHO is writing: if they are already bound, the message still counts like any other.
        var binding = await _bindings.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);
        if (binding is null || binding.Surface != command.Surface)
            return await RecordMessageAsync(command, now, cancellationToken).ConfigureAwait(false);

        // Meta redelivers: the same code from the same PSID after it was used is the same event again — and
        // a Failed binding whose person tapped the link again is a person who is writing, so it recovers.
        if (binding.Status != PlatformMessengerBindingStatus.Pending)
        {
            return binding.Status is PlatformMessengerBindingStatus.Active or PlatformMessengerBindingStatus.Failed
                && binding.PageScopedUserId == command.PageScopedUserId
                    ? await RecordMessageAsync(command, now, cancellationToken).ConfigureAwait(false)
                    : PlatformMessengerInboundResult.Rejected;
        }

        // Checked BEFORE anything is superseded: Activate would refuse these too, but only after the
        // person's working binding had been revoked and saved — a dead link must not disconnect anybody.
        if (!binding.IsAwaitingMessage(now) || binding.PageId != command.PageId)
            return PlatformMessengerInboundResult.Rejected;

        // One person cannot take another's PSID. A code proves its holder minted it, not that the
        // Facebook/Instagram account that used it is theirs to give away; the person with the OLD
        // FlowOS account revokes it there first.
        var holder = await _bindings
            .FindUsableByPsidAsync(command.PageId, command.Surface, command.PageScopedUserId, cancellationToken)
            .ConfigureAwait(false);
        if (holder is not null && holder.ActorId != binding.ActorId)
            return PlatformMessengerInboundResult.Rejected;

        // Superseding is two saves: the partial unique indexes are checked per statement and EF does not
        // order the UPDATEs of one save (see IPlatformMessengerBindingRepository.AddAsync).
        var superseded = (await _bindings.FindLiveForActorAsync(binding.ActorId, now, cancellationToken).ConfigureAwait(false))
            .Where(b => b.Id != binding.Id && b.Surface == command.Surface
                && b.Status is PlatformMessengerBindingStatus.Active or PlatformMessengerBindingStatus.Failed)
            .ToList();
        if (superseded.Count > 0)
        {
            foreach (var old in superseded)
                old.Revoke("superseded", now);
            await _bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            binding.Activate(command.PageId, command.PageScopedUserId, displayName: null, localeCode: null, now);
        }
        catch (InvalidOperationException)
        {
            return PlatformMessengerInboundResult.Rejected;
        }

        await _bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return PlatformMessengerInboundResult.Activated;
    }

    /// <summary>Called by the caller after a failed save, so one bad event cannot poison the next.</summary>
    public void DiscardUnsavedChanges() => _bindings.DiscardUnsavedChanges();

    private async Task<PlatformMessengerInboundResult> RecordMessageAsync(
        PlatformMessengerInboundCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!command.IsMessage)
            return PlatformMessengerInboundResult.Ignored;

        var binding = await _bindings
            .FindUsableByPsidAsync(command.PageId, command.Surface, command.PageScopedUserId, cancellationToken)
            .ConfigureAwait(false);
        if (binding is null)
            return PlatformMessengerInboundResult.Ignored;

        binding.RecordInboundMessage(now);
        await _bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return PlatformMessengerInboundResult.MessageRecorded;
    }
}
