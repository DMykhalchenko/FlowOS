// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Domain.Events;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Domain.Entities;

// #7121 / DEC-167 — a person's Facebook or Instagram binding on the FLOWOS-OPERATED platform Page, with
// no studio in it. docs/architecture/messenger-identity-binding.md → "Person-level binding".
//
// WHY IT IS NOT MessengerIdentityBinding. That one is ITenantOwned and keyed on (tenant, page, surface,
// PSID); a null TenantId would break the uniqueness and every query built on it — the reason DEC-101 gave
// for Telegram. A PSID is also page-scoped, so a binding without a studio can only be minted against a
// platform Page, and the studio-Page rows stay valid beside this one.
//
// WHY THE CODE AND THE BINDING ARE ONE AGGREGATE (as in PlatformTelegramBinding): the web mints the deep
// link while the person is signed in, so the actor is known before the code exists. The PSID is the part
// that arrives later — the opposite shape from the studio binding's Pending.
//
// A person has at most one ACTIVE binding per surface; activating a new one supersedes the old, which is
// the caller's job (revoke the set, then activate) and is backed by a partial unique index.
public sealed class PlatformMessengerBinding : IPlatformOwned, IHasDomainEvents
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    /// <summary>The mapped width of the <c>code</c> column, enforced here because the in-memory provider
    /// the tests run on ignores <c>HasMaxLength</c> (#5411).</summary>
    public const int CodeMaxLength = 16;

    private readonly List<object> _domainEvents = [];

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    public Guid Id { get; private set; }

    /// <summary>The person — known at issue time, never null.</summary>
    public PlatformActorId ActorId { get; private set; }

    public MessengerSurface Surface { get; private set; }

    /// <summary>The platform Page / IG account the code was minted against; a PSID is valid only there.</summary>
    public MetaPageId PageId { get; private set; }

    /// <summary>Single use and short lived — possession is the whole claim, so it dies on first use.</summary>
    public string Code { get; private set; } = string.Empty;

    public string? PageScopedUserId { get; private set; }
    public string? DisplayName { get; private set; }
    public string? LocaleCode { get; private set; }
    public PlatformMessengerBindingStatus Status { get; private set; }
    public string? FailureCode { get; private set; }
    public string? RevocationReason { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? ActivatedAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public DateTimeOffset? LastMessageAtUtc { get; private set; }

    public bool IsActive => Status == PlatformMessengerBindingStatus.Active;

    private PlatformMessengerBinding() { }

    /// <summary>A fresh code, sized to <see cref="CodeMaxLength"/> by construction: 12 random bytes are 16
    /// base64 characters once the padding is trimmed.</summary>
    public static string NewCode()
        => Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public static PlatformMessengerBinding Issue(
        PlatformActorId actorId, MessengerSurface surface, MetaPageId pageId, string code, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        if (code.Length > CodeMaxLength)
            throw new InvalidOperationException($"messenger.platform_binding.code_too_long: {code.Length} > {CodeMaxLength}");

        var binding = new PlatformMessengerBinding
        {
            Id = Guid.NewGuid(),
            ActorId = actorId,
            Surface = surface,
            PageId = pageId,
            Code = code,
            Status = PlatformMessengerBindingStatus.Pending,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(Lifetime),
        };
        binding._domainEvents.Add(new PlatformMessengerBindingIssued(binding.Id, actorId, surface, now));
        return binding;
    }

    /// <summary>True while a link has been issued, not yet used, and not yet expired — the
    /// «очікуємо повідомлення» state.</summary>
    public bool IsAwaitingMessage(DateTimeOffset now) =>
        Status == PlatformMessengerBindingStatus.Pending && now <= ExpiresAtUtc;

    /// <summary>The person's first message arrived carrying the code, with their real PSID/IGSID. Refused by
    /// the AGGREGATE, because Meta redelivers webhooks and a person can open a link twice.</summary>
    public void Activate(
        MetaPageId pageId, string pageScopedUserId, string? displayName, string? localeCode, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageScopedUserId);

        switch (Status)
        {
            case PlatformMessengerBindingStatus.Active:
                throw new InvalidOperationException("messenger.platform_binding.already_active");
            case PlatformMessengerBindingStatus.Revoked:
                throw new InvalidOperationException("messenger.platform_binding.revoked");
            case PlatformMessengerBindingStatus.Failed:
                throw new InvalidOperationException("messenger.platform_binding.failed");
        }

        if (now > ExpiresAtUtc)
            throw new InvalidOperationException("messenger.platform_binding.code_expired");

        // A PSID is valid only on the Page that received the message. The code was minted against PageId, so
        // a message carrying it on any OTHER Page (a studio Page, a second IG account) names a PSID that
        // could never be sent to from here — and would key the uniqueness index on the wrong pair.
        if (pageId != PageId)
            throw new InvalidOperationException("messenger.platform_binding.page_mismatch");

        PageScopedUserId = pageScopedUserId;
        DisplayName = displayName;
        LocaleCode = localeCode;
        Status = PlatformMessengerBindingStatus.Active;
        ActivatedAtUtc = now;
        LastMessageAtUtc = now;
        _domainEvents.Add(new PlatformMessengerBindingActivated(Id, ActorId, Surface, now));
    }

    /// <summary>Idempotent — the caller revokes a set (a person's older bindings) and must not have to know
    /// which were already revoked. A revoked person who messages the Page again is NOT re-activated; only a
    /// new code does that, which is a new binding. What Meta gave about the person is erased with it (#13761).</summary>
    public void Revoke(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status == PlatformMessengerBindingStatus.Revoked)
            return;

        Status = PlatformMessengerBindingStatus.Revoked;
        RevokedAtUtc = now;
        RevocationReason = reason;
        PageScopedUserId = null;
        DisplayName = null;
        LocaleCode = null;
        _domainEvents.Add(new PlatformMessengerBindingRevoked(Id, ActorId, Surface, reason, now));
    }

    /// <summary>A TERMINAL send failure on this PSID (recipient blocked, PSID invalid). A retryable one
    /// (rate limit, 5xx) must never reach here — it says nothing about the binding.</summary>
    public void MarkFailed(string failureCode, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);

        if (Status != PlatformMessengerBindingStatus.Active)
            throw new InvalidOperationException("messenger.platform_binding.not_active");

        Status = PlatformMessengerBindingStatus.Failed;
        FailureCode = failureCode;
        _domainEvents.Add(new PlatformMessengerBindingFailed(Id, ActorId, Surface, failureCode, now));
    }

    /// <summary>An inbound message from the bound person reopens the 24 h standard window. On a
    /// <c>Failed</c> binding it also RECOVERS it: the person writing to the Page proves the PSID works
    /// again (they unblocked it), and the failure was never their choice the way a revocation is. A revoked
    /// binding is not recovered — only a new code reconnects that one.</summary>
    public void RecordInboundMessage(DateTimeOffset now)
    {
        switch (Status)
        {
            case PlatformMessengerBindingStatus.Active:
                break;
            case PlatformMessengerBindingStatus.Failed:
                Status = PlatformMessengerBindingStatus.Active;
                FailureCode = null;
                break;
            default:
                throw new InvalidOperationException("messenger.platform_binding.not_active");
        }

        LastMessageAtUtc = now;
    }

    // Only an ACTIVE binding can be sent to, whatever its last message says.
    public bool IsWithinMessagingWindow(DateTimeOffset now) =>
        Status == PlatformMessengerBindingStatus.Active
        && LastMessageAtUtc is not null && now - LastMessageAtUtc.Value < TimeSpan.FromHours(24);
}
