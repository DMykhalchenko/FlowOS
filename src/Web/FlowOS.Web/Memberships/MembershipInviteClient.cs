// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.CRM;
using FlowOS.Web.Booking;
using FlowOS.Web.Platform;
using FlowOS.Web.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Memberships;

public enum MembershipInviteState
{
    Unknown,
    Gone,
    Full,
    AlreadyOn,
    Offer,
    Joined,
    Blocked,
}

/// <summary>DEC-451 — what the holder of an invitation link is shown: the plan and what is left of it, never another member.</summary>
public sealed record MembershipInviteSheet(
    MembershipInviteState State,
    string OwnerName = "",
    string SpaceName = "",
    string SpaceSlug = "",
    string PlanName = "",
    int Remaining = 0,
    int Total = 0,
    bool IsUnlimited = false,
    PlanScope Scope = PlanScopes.Default,
    DateTimeOffset ValidUntil = default,
    Guid MembershipId = default)
{
    public static MembershipInviteSheet Unknown { get; } = new(MembershipInviteState.Unknown);
}

public interface IMembershipInviteClient
{
    Task<MembershipInviteSheet> ReadAsync(string code, PlatformActorId? viewer, CancellationToken cancellationToken);

    Task<MembershipInviteSheet> AcceptAsync(string code, PlatformActorId actor, CancellationToken cancellationToken);
}

public sealed class MembershipInviteClient : IMembershipInviteClient
{
    // A space that must act first (an erased or merged card): the person is told to ask the space, not shown an error.
    private static readonly string[] SpaceMustAct = GiftRedemptionClient.SpaceMustAct;

    private readonly IServiceScopeFactory _scopeFactory;

    public MembershipInviteClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<MembershipInviteSheet> ReadAsync(string code, PlatformActorId? viewer, CancellationToken cancellationToken)
    {
        if (!GiftCode.TryParse(code, out var parsed))
            return MembershipInviteSheet.Unknown;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var invite = await sp.GetRequiredService<IMembershipInviteRepository>().FindByCodeAsync(parsed, cancellationToken).ConfigureAwait(false);
        if (invite is null)
            return MembershipInviteSheet.Unknown;

        var membership = await sp.GetRequiredService<IMembershipRepository>().FindAsync(invite.MembershipId, invite.TenantId, cancellationToken).ConfigureAwait(false);
        if (membership is null)
            return MembershipInviteSheet.Unknown;

        var clients = sp.GetRequiredService<IClientRepository>();
        var tenant = await sp.GetRequiredService<ITenantRepository>().FindAsync(invite.TenantId, cancellationToken).ConfigureAwait(false);
        var owner = await clients.FindAsync(new ClientId(membership.ClientId.Value), invite.TenantId, cancellationToken).ConfigureAwait(false);
        var mine = viewer is { } actor ? await clients.FindByLinkedActorAsync(invite.TenantId, actor, cancellationToken).ConfigureAwait(false) : null;
        var today = DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today);
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();

        var state =
            mine is not null && membership.IsUsedBy(new MembershipClientId(mine.Id.Value)) ? MembershipInviteState.AlreadyOn
            : !invite.IsOpen(now) || !membership.IsShared || membership.HasLapsedOn(today) || (!membership.IsUnlimited && membership.RemainingVisits <= 0) ? MembershipInviteState.Gone
            : membership.Members.Count + 1 >= membership.Seats ? MembershipInviteState.Full
            : MembershipInviteState.Offer;

        return new MembershipInviteSheet(
            state, owner?.FirstName ?? string.Empty, tenant?.Name ?? string.Empty, tenant?.Slug ?? string.Empty, membership.PlanName,
            membership.RemainingVisits, membership.IsUnlimited ? 0 : membership.RemainingVisits + membership.ConsumedVisits.Count, membership.IsUnlimited,
            membership.Scope, membership.ValidUntil, membership.Id.Value);
    }

    public async Task<MembershipInviteSheet> AcceptAsync(string code, PlatformActorId actor, CancellationToken cancellationToken)
    {
        // Judged BEFORE a client record is made: a dead link must not add the presser to the space's list.
        var sheet = await ReadAsync(code, actor, cancellationToken).ConfigureAwait(false);
        if (sheet.State != MembershipInviteState.Offer)
            return sheet;

        var parsed = GiftCode.Parse(code);
        TenantId tenantId;
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            tenantId = (await scope.ServiceProvider.GetRequiredService<IMembershipInviteRepository>().FindByCodeAsync(parsed, cancellationToken).ConfigureAwait(false))!.TenantId;
        }

        if (await ResolveClientAsync(tenantId, actor, cancellationToken).ConfigureAwait(false) is not { } clientId)
            return sheet with { State = MembershipInviteState.Blocked };

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<AcceptMembershipInviteHandler>()
                .HandleAsync(new AcceptMembershipInviteCommand(parsed, new MembershipClientId(clientId), actor), cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return await AfterRaceAsync(code, actor, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return await AfterRaceAsync(code, actor, cancellationToken).ConfigureAwait(false);
        }

        return sheet with { State = MembershipInviteState.Joined };
    }

    // Somebody else took the seat or the link between the read and the write: say what it is now. A link that still reads as open failed for another reason.
    private async Task<MembershipInviteSheet> AfterRaceAsync(string code, PlatformActorId actor, CancellationToken cancellationToken)
    {
        var now = await ReadAsync(code, actor, cancellationToken).ConfigureAwait(false);
        return now.State == MembershipInviteState.Offer ? throw new InvalidOperationException(DomainErrorCodes.Membership.InviteUnavailable) : now;
    }

    private async Task<Guid?> ResolveClientAsync(TenantId tenantId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            try
            {
                var command = await sp.GetRequiredService<ILinkedClientCommandLookup>()
                    .ForAsync(tenantId, actor, ClientOrigin.Membership, cancellationToken).ConfigureAwait(false);
                return (await sp.GetRequiredService<ResolveOrCreateLinkedClientHandler>().HandleAsync(command, cancellationToken).ConfigureAwait(false)).Value;
            }
            catch (InvalidOperationException ex) when (SpaceMustAct.Contains(ex.Message))
            {
                return null;
            }
            catch (DbUpdateException ex) when (attempt == 1 && ex.IsUniqueViolation())
            {
            }
            catch (InvalidOperationException ex) when (attempt == 1 && ex.Message == DomainErrorCodes.Crm.ClientDuplicate)
            {
            }
        }
    }
}
