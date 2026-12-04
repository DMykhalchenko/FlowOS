// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Auth;

// Adds the tenant_id claim so tenant-scoped authorization and the workspace shell can
// resolve the active studio. Role claims are already emitted by the base factory.
internal sealed class FlowOsUserClaimsPrincipalFactory
    : UserClaimsPrincipalFactory<FlowOSUser, FlowOSRole>
{
    // Mirrors FlowOS.Web.Components.FlowClaimTypes.TenantIdSnakeCase (internal to the Web assembly).
    private const string TenantIdClaimType = "tenant_id";

    // #5137 — mirrors FlowOS.Web.Components.FlowClaimTypes.PhoneConfirmed.
    private const string PhoneConfirmedClaimType = "phone_confirmed";

    // #10222 / DEC-401 — mirrors FlowOS.Web.Components.FlowClaimTypes.ReviewExemption.
    private const string ReviewExemptionClaimType = "review_exemption";

    // DEC-432 / #12166 — mirrors FlowOS.Web.Components.FlowClaimTypes.AccountKeyConfirmed.
    private const string AccountKeyConfirmedClaimType = "account_key_confirmed";

    private readonly IReleaseFlagGate? _releaseFlags;
    private readonly TimeProvider _clock;
    private readonly ITelegramKeyBinding? _telegramKeyBinding;

    // The gate and the clock are optional so a host that builds its own service collection (a test fixture) keeps
    // working: no gate means the flag is off, which is today's behaviour.
    public FlowOsUserClaimsPrincipalFactory(
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        IOptions<IdentityOptions> options,
        IReleaseFlagGate? releaseFlags = null,
        TimeProvider? clock = null,
        ITelegramKeyBinding? telegramKeyBinding = null)
        : base(userManager, roleManager, options)
    {
        _releaseFlags = releaseFlags;
        _clock = clock ?? TimeProvider.System;
        _telegramKeyBinding = telegramKeyBinding;
    }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(FlowOSUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        // PlatformActorId = the user's Identity GUID; read by practitioner pages and the space switcher
        // without requiring a DB round-trip on every request.
        identity.AddClaim(new Claim("platform_actor_id", user.Id.ToString()));

        if (user.TenantId is { } tenantId)
            identity.AddClaim(new Claim(TenantIdClaimType, tenantId.ToString()));

        // #5137 — emitted ONLY when confirmed, so its ABSENCE is the gated state. That direction is
        // deliberate and is the whole reason a claim is safe here at all.
        //
        // The phone is the account identifier (DEC-116 (ruling 3 is DEC-117's)) and is confirmed by a Telegram webhook — a
        // DIFFERENT request from the person's own circuit, which therefore cannot re-issue their cookie.
        // So this claim is stale for exactly as long as it takes them to come back from Telegram, and a
        // gate that trusted it to RELEASE would hold someone who has already satisfied it, showing them
        // an exit that looks pressed and does nothing.
        //
        // Absent-means-gated makes every staleness err toward holding, never toward letting through, and
        // the release decision belongs to a real read + RefreshSignInAsync on the settings surface — see
        // docs/ui/pages/me/settings/spec.md. Claim answers "hold?"; the database answers "release?".
        if (user.PhoneNumberConfirmed)
            identity.AddClaim(new Claim(PhoneConfirmedClaimType, "true"));

        // #10222 / DEC-401 — a DISTINCT claim, never phone_confirmed: that one says "this number was proved" and the
        // settings page asserts it against the database, so lending it to an account with no number would be a lie
        // told in two places. Absent-means-gated holds here too: the claim exists only while the flag is on AND the
        // exemption is in force now, so a lapse, a revoke or the flag going off all err toward holding.
        if (_releaseFlags?.IsEnabled(ReleaseFlags.AccountReviewAccount) == true && user.HoldsReviewExemption(_clock.GetUtcNow()))
            identity.AddClaim(new Claim(ReviewExemptionClaimType, "true"));

        // DEC-432 / #12166 — a DISTINCT claim again, never phone_confirmed: an e-mail- or Telegram-keyed account has no number to have proved. Only for a
        // key that is not a phone (a phone key keeps the claim above as its only pass), only while the flag is on, and only when the key is confirmed —
        // absent-means-gated, as for the other two.
        // A Telegram key passes only while its id is actively bound to this account (DEC-432 item 3); no binding probe means it does not pass.
        if (_releaseFlags?.IsEnabled(ReleaseFlags.AccountKeyWithoutPhone) == true
            && user.KeyKind is not AccountKeyKind.Phone
            && user.HoldsConfirmedKey
            && (user.TelegramKeyId is not { } telegramUserId
                || (_telegramKeyBinding is not null && await _telegramKeyBinding.IsBoundAsync(telegramUserId, user.Id, CancellationToken.None))))
            identity.AddClaim(new Claim(AccountKeyConfirmedClaimType, "true"));

        return identity;
    }
}
