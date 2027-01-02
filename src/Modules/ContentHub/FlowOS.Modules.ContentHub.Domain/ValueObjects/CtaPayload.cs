// SPDX-License-Identifier: Apache-2.0
using System.Runtime.CompilerServices;

// Reconstitution-only: Infrastructure must be able to load a row written before INV-CONTENT-004
// existed (a literal `tel:` href) without re-running the authoring-time guard on every page view.
[assembly: InternalsVisibleTo("FlowOS.Modules.ContentHub.Infrastructure")]

namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

// Append-only, explicit numbering (AGENTS.md — ordinal-persisted enums).
public enum CtaHrefKind
{
    Literal = 0,
    TenantFact = 1,
}

// The allowlist of tenant facts a CTA may address instead of copying. Deliberately closed rather than
// an arbitrary property path, so "addressable" always means exactly what is on this list.
public enum TenantFact
{
    Telephone = 0,
    ScheduleUrl = 1,
}

public readonly record struct CtaPayload
{
    public const int LabelMaxLength = 200;
    public const int UrlMaxLength = 2_000;

    public string Label { get; }
    public CtaHrefKind HrefKind { get; }
    public string? LiteralUrl { get; }
    public TenantFact? Fact { get; }

    /// <summary>Url is the literal href when HrefKind is Literal, or null when the CTA addresses a tenant fact.</summary>
    public string? Url => HrefKind == CtaHrefKind.Literal ? LiteralUrl : null;

    private CtaPayload(string label, CtaHrefKind hrefKind, string? literalUrl, TenantFact? fact)
    {
        Label = label;
        HrefKind = hrefKind;
        LiteralUrl = literalUrl;
        Fact = fact;
    }

    /// <summary>A CTA whose href is an author-typed literal.</summary>
    public static CtaPayload Literal(string label, string url)
    {
        if (string.IsNullOrWhiteSpace(label))
            throw new InvalidOperationException("content.block.cta_label_required");
        if (string.IsNullOrWhiteSpace(url))
            throw new InvalidOperationException("content.block.cta_url_required");
        if (label.Length > LabelMaxLength)
            throw new InvalidOperationException("content.block.cta_label_too_long");
        if (url.Length > UrlMaxLength)
            throw new InvalidOperationException("content.block.url_too_long");

        // INV-CONTENT-004: a phone target must address TenantFact.Telephone, never a literal tel: — the
        // one chokepoint every caller (composition, admin editor, a future importer) must pass through.
        if (url.StartsWith("tel:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("content.block.cta_literal_tel_forbidden");
        if (!FollowedAddress.IsFollowed(url))
            throw new InvalidOperationException("content.block.cta_url_invalid");

        return new CtaPayload(label, CtaHrefKind.Literal, url, null);
    }

    /// <summary>A CTA that addresses a tenant fact, resolved fresh at render time — never a stored copy.</summary>
    public static CtaPayload AddressingFact(string label, TenantFact fact)
    {
        if (string.IsNullOrWhiteSpace(label))
            throw new InvalidOperationException("content.block.cta_label_required");
        if (label.Length > LabelMaxLength)
            throw new InvalidOperationException("content.block.cta_label_too_long");

        return new CtaPayload(label, CtaHrefKind.TenantFact, null, fact);
    }

    /// <summary>
    /// Reconstitutes a literal CTA from storage without re-running INV-CONTENT-004. Used only when
    /// loading a row written before this invariant existed — a page saved again goes through
    /// <see cref="Literal"/> like any other authoring path and is guarded normally.
    /// </summary>
    internal static CtaPayload ReconstituteLegacyLiteral(string label, string url) =>
        new(label, CtaHrefKind.Literal, url, null);
}
