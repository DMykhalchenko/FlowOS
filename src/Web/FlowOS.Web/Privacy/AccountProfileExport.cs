// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Privacy;

/// <summary>
/// The account itself, as the person who owns it should be able to read it (#4698).
/// </summary>
/// <remarks>
/// <para>Everything else in the export arrives through the personal-data projection, which is fed by
/// DOMAIN EVENTS (<c>ICarriesPersonalData</c>). The account has none: <c>FlowOSUser</c> is an
/// <c>IdentityUser</c>, written by ASP.NET Identity, and it raises nothing an interceptor could see. So
/// this is a direct read at assembly time — the same shape, and for the same reason, as the
/// practitioner's trust history (DEC-089): a fact that is not describable as an event still belongs in
/// the file.</para>
///
/// <para><b>What is deliberately NOT here:</b> the password hash, the security and concurrency stamps,
/// and the lockout counters. They are credentials and machinery, not facts about the person — handing
/// back a hash discloses nothing anyone is owed and weakens the account of whoever opens the archive.
/// Art. 15 asks for the personal data; it does not ask for the lock.</para>
/// </remarks>
public sealed record AccountProfileExport(
    Guid AccountId,
    string? Email,
    bool EmailConfirmed,
    string? UserName,
    string? PhoneNumber,
    bool PhoneNumberConfirmed,
    bool TwoFactorEnabled,
    Guid? TenantId,
    string? ActiveFacetRole,
    string? AvatarRef,
    AccountAttributionExport? Attribution,
    // #4521 — a Facebook id kept after the person disconnected, solely so a later erasure can still find
    // them. It is retained data ABOUT this person, so a subject-access request that omitted it would be
    // the export deciding what the person is allowed to know about what we keep.
    string? RetainedFacebookUserId,
    IReadOnlyList<string> Roles);

/// <summary>How this person first arrived, captured before the account existed.</summary>
public sealed record AccountAttributionExport(
    string? UtmSource,
    string? UtmMedium,
    string? UtmCampaign,
    string? UtmTerm,
    string? UtmContent,
    string? ReferrerHost);

/// <summary>Reads the account behind an actor. Null when no account exists for that id.</summary>
public interface IAccountProfileSource
{
    Task<AccountProfileExport?> ReadAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
