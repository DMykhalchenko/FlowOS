// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

public enum PhoneClaimOutcome
{
    Adopted,
    Declined,
    Expired,
    Used,
    Invalid,
}

/// <param name="Sent">A letter is on its way (or one is already, issued moments ago). False: the account cannot be asked — it has no email, or the letter could not be sent.</param>
/// <param name="MaskedEmail">What the person who proved the phone may read of the address the letter went to.</param>
public sealed record PhoneClaimIssued(bool Sent, string? MaskedEmail);

public sealed record PhoneClaimPreview(PhoneClaimStanding Standing, string? MaskedPhone);

public interface IPhoneClaimService
{
    /// DEC-365: the number was proved by SMS and is held by this email-keyed account. Issues the claim and sends the letter.
    Task<PhoneClaimIssued> IssueAndSendAsync(Guid holderAccountId, AccountPhoneKey phone, string baseUrl, CancellationToken cancellationToken);

    /// What a link says before anyone answers: still good, expired, used or not this one. Changes nothing.
    Task<PhoneClaimPreview> PreviewAsync(string? token, CancellationToken cancellationToken);

    /// «Так, це я» (<c>yes</c>) or «Це не я» (<c>no</c>). Single-use: the claim is marked used, never deleted, so a second click says «already used».
    Task<PhoneClaimOutcome> ResolveAsync(string? token, string? answer, CancellationToken cancellationToken);
}

// DEC-365 (#7378). The pending claim lives on the account it is about (Identity's own user-token table, one name, one value), so no new table and no
// second place to forget to clean. The link carries the account id and the claim's nonce — nothing else is trusted from the request.
//
// Every operation takes its own scope: this is a Web composition type, and a UserManager (its DbContext) is shared by everything on a circuit (ADR-0014).
internal sealed class PhoneClaimService(
    IServiceScopeFactory scopes,
    ILogger<PhoneClaimService> logger,
    TimeProvider? clock = null) : IPhoneClaimService
{
    public const string TokenProvider = "FlowOS";
    public const string TokenName = "PhoneClaim";
    public const string Route = "/account/phone-claim";

    // The same person pressing «continue» twice, or a second tab: the letter that is already on its way is the answer, not a second letter.
    private static readonly TimeSpan ResendFloor = TimeSpan.FromMinutes(2);

    private DateTimeOffset Now => (clock ?? TimeProvider.System).GetUtcNow();

    public async Task<PhoneClaimIssued> IssueAndSendAsync(
        Guid holderAccountId, AccountPhoneKey phone, string baseUrl, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var holder = await users.FindByIdAsync(holderAccountId.ToString());
        if (holder is null || string.IsNullOrWhiteSpace(holder.Email) || !holder.HoldsPhone(phone))
            return new PhoneClaimIssued(false, null);

        var masked = PhoneClaimMasks.Email(holder.Email);
        var now = Now;
        var existing = await ReadAsync(users, holder);
        if (existing is { IsUsed: false } pending && pending.Phone == phone && now - pending.IssuedAtUtc < ResendFloor)
            return new PhoneClaimIssued(true, masked);

        var claim = PhoneClaim.Issue(phone, now);
        await users.SetAuthenticationTokenAsync(holder, TokenProvider, TokenName, claim.Serialize());

        var origin = baseUrl.TrimEnd('/');
        var link = $"{origin}{Route}?token={Uri.EscapeDataString(TokenFor(holder.Id, claim.Nonce))}";
        var mailer = scope.ServiceProvider.GetRequiredService<IPhoneClaimMailer>();
        var sent = await mailer.SendAsync(
            holder.Email, PhoneClaimMasks.Phone(phone), $"{link}&answer=yes", $"{link}&answer=no", baseUrl, cancellationToken);
        if (!sent)
        {
            await users.RemoveAuthenticationTokenAsync(holder, TokenProvider, TokenName);
            return new PhoneClaimIssued(false, null);
        }

        return new PhoneClaimIssued(true, masked);
    }

    public async Task<PhoneClaimPreview> PreviewAsync(string? token, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var (user, claim, nonce) = await LoadAsync(users, token);
        if (user is null || claim is null)
            return new PhoneClaimPreview(PhoneClaimStanding.Invalid, null);

        var standing = claim.StandingOf(nonce, Now);
        return new PhoneClaimPreview(standing, standing == PhoneClaimStanding.Valid ? PhoneClaimMasks.Phone(claim.Phone) : null);
    }

    public async Task<PhoneClaimOutcome> ResolveAsync(string? token, string? answer, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var (user, claim, nonce) = await LoadAsync(users, token);
        if (user is null || claim is null)
            return PhoneClaimOutcome.Invalid;

        switch (claim.StandingOf(nonce, Now))
        {
            case PhoneClaimStanding.Expired:
                return PhoneClaimOutcome.Expired;
            case PhoneClaimStanding.Used:
                return PhoneClaimOutcome.Used;
            case PhoneClaimStanding.Invalid:
                return PhoneClaimOutcome.Invalid;
        }

        if (answer is not ("yes" or "no"))
            return PhoneClaimOutcome.Invalid;

        if (answer == "no")
        {
            user.ReleaseClaimedPhone(claim.Phone);
            if (!(await users.UpdateAsync(user)).Succeeded)
                return await AlreadyAnsweredAsync(users, user);

            await MarkUsedAsync(users, user, claim);
            return PhoneClaimOutcome.Declined;
        }

        // The number may have become another account's KEY since the letter went out (somebody registered it) or been confirmed by another: one number
        // cannot also key this account, and the claim stays unanswered — the number is still in this profile, and «Це не я» still removes it.
        switch (await AccountPhoneClaimAdoption.AdoptAsync(users, user, claim.Phone, cancellationToken))
        {
            case PhoneClaimAdoptionResult.Adopted:
                await MarkUsedAsync(users, user, claim);
                return PhoneClaimOutcome.Adopted;
            case PhoneClaimAdoptionResult.Failed:
                // The concurrency stamp is what makes a double click or two tabs resolve to one answer: the second finds it moved and reads the claim as used.
                logger.LogWarning("Phone claim for account {AccountId} was not adopted (the update was refused).", user.Id);
                return await AlreadyAnsweredAsync(users, user);
            default:
                logger.LogWarning("Phone claim for account {AccountId} cannot be adopted: the number is no longer this account's to take.", user.Id);
                return PhoneClaimOutcome.Invalid;
        }
    }

    private async Task<PhoneClaimOutcome> AlreadyAnsweredAsync(UserManager<FlowOSUser> users, FlowOSUser user)
    {
        var current = await ReadAsync(users, (await users.FindByIdAsync(user.Id.ToString())) ?? user);
        return current is { IsUsed: true } ? PhoneClaimOutcome.Used : PhoneClaimOutcome.Invalid;
    }

    private static async Task MarkUsedAsync(UserManager<FlowOSUser> users, FlowOSUser user, PhoneClaim claim) =>
        await users.SetAuthenticationTokenAsync(user, TokenProvider, TokenName, claim.MarkUsed().Serialize());

    private static async Task<PhoneClaim?> ReadAsync(UserManager<FlowOSUser> users, FlowOSUser user) =>
        PhoneClaim.TryParse(await users.GetAuthenticationTokenAsync(user, TokenProvider, TokenName), out var claim) ? claim : null;

    private static async Task<(FlowOSUser? User, PhoneClaim? Claim, string? Nonce)> LoadAsync(UserManager<FlowOSUser> users, string? token)
    {
        if (!TryParseToken(token, out var userId, out var nonce))
            return (null, null, null);

        var user = await users.FindByIdAsync(userId.ToString());
        return user is null ? (null, null, null) : (user, await ReadAsync(users, user), nonce);
    }

    public static string TokenFor(Guid userId, string nonce) => $"{userId:N}.{nonce}";

    private static bool TryParseToken(string? token, out Guid userId, out string nonce)
    {
        userId = Guid.Empty;
        nonce = string.Empty;
        var dot = token?.IndexOf('.') ?? -1;
        if (dot != 32 || !Guid.TryParseExact(token![..dot], "N", out userId))
            return false;

        nonce = token[(dot + 1)..];
        return nonce.Length > 0;
    }
}
