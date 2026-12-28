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
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using FlowOS.Web.Platform;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Memberships;

/// <summary>Which of the boards `GiftRedeem*` a gift reads as (D52-X39c, #11551).</summary>
public enum GiftView
{
    /// <summary>The text is not a code, or no gift has it.</summary>
    Unknown,

    /// <summary>It can be activated.</summary>
    Offer,

    /// <summary>It can be activated by someone, but not now: the space is suspended, or the viewer is blocked there. The gift does not burn.</summary>
    Blocked,

    /// <summary>This very press made the membership.</summary>
    Activated,

    /// <summary>The viewer activated it earlier.</summary>
    Mine,

    /// <summary>It was activated from another account (or the viewer is not signed in).</summary>
    Taken,

    Expired,

    Refunded,

    /// <summary>The viewer is the teacher who sells it: there is nothing for them to activate.</summary>
    Own,
}

/// <summary>The words and terms of a gift, with the space they belong to. <see cref="GiverName"/> is null when the buyer has no name fit to show; a <see cref="SpaceSuspended"/> space takes no booking and
/// the page offers no way into it (D52-X39f).</summary>
public sealed record GiftDetails(
    Guid TenantId,
    string StudioName,
    string StudioSlug,
    bool SpaceSuspended,
    string? GiverName,
    string RecipientName,
    string? Wish,
    DateTimeOffset ValidUntil,
    DateTimeOffset? ActivatedAt,
    string PlanName,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    int? FirstVisitStartWithinDays,
    PlanScope Scope,
    bool FromTeacher = false,
    DateOnly? EndsIfActivatedToday = null);

/// <summary><see cref="Gift"/> is null exactly when <see cref="View"/> is <see cref="GiftView.Unknown"/>.</summary>
public sealed record GiftSheet(GiftView View, GiftDetails? Gift)
{
    public static GiftSheet Unknown { get; } = new(GiftView.Unknown, null);
}

/// <summary>Everything `/gift/{Code}` reads or does. The code opens the gift for whoever holds it, so nothing here ever logs it.</summary>
public interface IGiftRedemptionClient
{
    Task<GiftSheet> ReadAsync(string code, PlatformActorId? viewer, CancellationToken cancellationToken);

    /// <summary>
    /// «Активувати»: the recipient's client record in the space (made as a membership purchase makes one) and the membership, once per gift. Answers with the state the gift is in afterwards;
    /// throws only for an unexpected failure, which leaves the gift as it was.
    /// </summary>
    Task<GiftSheet> ActivateAsync(string code, PlatformActorId recipient, CancellationToken cancellationToken);
}

public sealed class GiftRedemptionClient : IGiftRedemptionClient
{
    // Refusals that only the space can lift: its record for this person is blocked, erased, or bound to another account. Pressing again cannot help, so they read as «Зверніться до простору».
    internal static readonly string[] SpaceMustAct = ["crm.client_blocked", "crm.client_already_linked_to_different_actor", "crm.client_erased"];

    // ADR-0014: one child scope per operation, never constructor-injected repositories or handlers.
    private readonly IServiceScopeFactory _scopeFactory;

    public GiftRedemptionClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<GiftSheet> ReadAsync(string code, PlatformActorId? viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var gift = await sp.GetRequiredService<GetGiftByCodeQueryHandler>()
            .HandleAsync(new GetGiftByCodeQuery(code, viewer), cancellationToken).ConfigureAwait(false);
        if (gift is null)
            return await ReadTeacherAsync(sp, code, viewer, cancellationToken).ConfigureAwait(false);

        var tenant = await sp.GetRequiredService<ITenantRepository>().FindAsync(gift.TenantId, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return GiftSheet.Unknown;

        var giver = await GiverNameAsync(sp, gift.Buyer, cancellationToken).ConfigureAwait(false);

        var view = gift.State switch
        {
            GiftState.Activated => gift.ActivatedByViewer ? GiftView.Mine : GiftView.Taken,
            GiftState.Expired => GiftView.Expired,
            GiftState.Refunded => GiftView.Refunded,
            _ when tenant.Status != TenantStatus.Active => GiftView.Blocked,
            _ when viewer is { } actor && await IsBlockedAsync(sp, gift.TenantId, actor, cancellationToken).ConfigureAwait(false) => GiftView.Blocked,
            _ => GiftView.Offer,
        };

        return new GiftSheet(view, new GiftDetails(
            gift.TenantId.Value, tenant.Name, tenant.Slug, tenant.Status != TenantStatus.Active, GiftGiverName.Presentable(giver), gift.RecipientName, gift.Wish, gift.ValidUntil, gift.ActivatedAt,
            gift.PlanName, gift.VisitCount, gift.IsUnlimited, gift.ValidityDays, gift.FirstVisitStartWithinDays, gift.Scope));
    }

    public async Task<GiftSheet> ActivateAsync(string code, PlatformActorId recipient, CancellationToken cancellationToken)
    {
        // Judged BEFORE a client record is made: a spent, expired or refused gift must not add the presser to the space's list. One window stays, accepted: of two ACCOUNTS pressing at the same moment the
        // loser reads «Taken» with their record already made (CRM and Memberships do not share a transaction) — the same record a purchase that is never paid leaves.
        var sheet = await ReadAsync(code, recipient, cancellationToken).ConfigureAwait(false);
        if (sheet is not { View: GiftView.Offer, Gift: { } gift })
            return sheet;

        if (gift.FromTeacher)
            return await ActivateTeacherAsync(code, recipient, sheet, cancellationToken).ConfigureAwait(false);

        var tenantId = new TenantId(gift.TenantId);
        if (await ResolveRecipientAsync(tenantId, recipient, cancellationToken).ConfigureAwait(false) is not { } clientId)
            return sheet with { View = GiftView.Blocked };

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            // The space's calendar day: a term that starts today by UTC would start yesterday for a Kyiv evening.
            var today = DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today);
            await sp.GetRequiredService<ActivateMembershipGiftHandler>()
                .HandleAsync(new ActivateMembershipGiftCommand(code, tenantId, recipient, new MembershipClientId(clientId), today), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // Somebody else changed the gift between the read and the write: say what it is now. If it still reads as open, the refusal was something else.
            var now = await ReadAsync(code, recipient, cancellationToken).ConfigureAwait(false);
            if (now.View == GiftView.Offer)
                throw;
            return now;
        }

        return sheet with { View = GiftView.Activated };
    }

    // A buyer who deleted their account is no one's name on the gift: it reads «Подарунок», with no «від …» (#12080).
    private static async Task<string?> GiverNameAsync(IServiceProvider sp, PlatformActorId buyer, CancellationToken cancellationToken)
        => await sp.GetRequiredService<IActorAddressResolver>().FindLiveAccountAsync(buyer, cancellationToken).ConfigureAwait(false) is null
            ? null
            : (await LinkedClientIdentityResolver.ResolveAsync(
                sp.GetRequiredService<IStudentClient>(), sp.GetRequiredService<IPractitionerClient>(), user: null, buyer, cancellationToken).ConfigureAwait(false)).DisplayName;

    // D52-X88 — a teacher with no space sells gifts too: the same page, with the teacher where the space stands.
    private static async Task<GiftSheet> ReadTeacherAsync(IServiceProvider sp, string code, PlatformActorId? viewer, CancellationToken cancellationToken)
    {
        var gift = await sp.GetRequiredService<GetTeacherGiftByCodeQueryHandler>()
            .HandleAsync(new GetTeacherGiftByCodeQuery(code, viewer), cancellationToken).ConfigureAwait(false);
        if (gift is null)
            return GiftSheet.Unknown;

        var teacher = await sp.GetRequiredService<IPractitionerProfileRepository>().FindByActorAsync(gift.TeacherId, cancellationToken).ConfigureAwait(false);
        if (teacher is null)
        {
            // A paid gift that reads as «not found» must be findable in the log. The code is not logged: it opens the gift.
            sp.GetService<ILogger<GiftRedemptionClient>>()?.LogWarning("A teacher gift was opened but teacher {TeacherId} has no profile.", gift.TeacherId.Value);
            return GiftSheet.Unknown;
        }

        var giver = await GiverNameAsync(sp, gift.Buyer, cancellationToken).ConfigureAwait(false);
        var view = gift.State switch
        {
            GiftState.Activated => gift.ActivatedByViewer ? GiftView.Mine : GiftView.Taken,
            GiftState.Expired => GiftView.Expired,
            GiftState.Refunded => GiftView.Refunded,
            _ when viewer == gift.TeacherId => GiftView.Own,
            _ => GiftView.Offer,
        };

        var today = DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today);
        return new GiftSheet(view, new GiftDetails(
            Guid.Empty, teacher.DisplayName, teacher.Slug.Value ?? string.Empty, SpaceSuspended: false, GiftGiverName.Presentable(giver), gift.RecipientName, gift.Wish, gift.ValidUntil, gift.ActivatedAt,
            gift.PlanName, gift.VisitCount, gift.IsUnlimited, gift.ValidityDays, FirstVisitStartWithinDays: null, gift.Scope,
            FromTeacher: true, EndsIfActivatedToday: today.AddDays(gift.ValidityDays - 1)));
    }

    private async Task<GiftSheet> ActivateTeacherAsync(string code, PlatformActorId recipient, GiftSheet sheet, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            var today = DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today);
            await sp.GetRequiredService<ActivateTeacherMembershipGiftHandler>()
                .HandleAsync(new ActivateTeacherMembershipGiftCommand(code, recipient, today), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // Somebody else changed the gift between the read and the write: say what it is now. If it still reads as open, the refusal was something else.
            var now = await ReadAsync(code, recipient, cancellationToken).ConfigureAwait(false);
            if (now.View == GiftView.Offer)
                throw;
            return now;
        }

        return sheet with { View = GiftView.Activated };
    }

    private static async Task<bool> IsBlockedAsync(IServiceProvider sp, TenantId tenantId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        var clients = sp.GetRequiredService<IClientRepository>();
        var client = await clients.FindByLinkedActorAsync(tenantId, actor, cancellationToken).ConfigureAwait(false);
        if (client is null)
        {
            // The record the purchase path would bind this account to: the space's own one under the same CONFIRMED e-mail (#11606, #12190).
            var user = await sp.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(actor.Value.ToString()).ConfigureAwait(false);
            if (user is not null && FlowOS.Web.Account.AccountIdentity.Of(user, displayName: null).ConfirmedEmail is { } email)
                client = await clients.FindByEmailAsync(tenantId, email, cancellationToken).ConfigureAwait(false);
        }

        return client?.Status == ClientStatus.Blocked;
    }

    /// <summary>The recipient's client record in the space, or null when only the space can let them have one (<see cref="SpaceMustAct"/>). Two first presses race to create it; the loser reads the winner's on a second try.</summary>
    private async Task<Guid?> ResolveRecipientAsync(TenantId tenantId, PlatformActorId recipient, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            try
            {
                var command = await sp.GetRequiredService<ILinkedClientCommandLookup>()
                    .ForAsync(tenantId, recipient, ClientOrigin.Membership, cancellationToken).ConfigureAwait(false);
                var clientId = await sp.GetRequiredService<ResolveOrCreateLinkedClientHandler>().HandleAsync(command, cancellationToken).ConfigureAwait(false);
                return clientId.Value;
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
