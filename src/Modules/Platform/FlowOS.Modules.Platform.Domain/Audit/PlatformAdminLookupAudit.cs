// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Audit;

// #5879 — the record that a platform operator looked at people. Owned by the platform itself, so
// IPlatformGlobal: no TenantId (a lookup spans studios) and no PlatformActorId (the operator is named by
// a string, the ConversionLead.ResolvedBy precedent, because PlatformGlobalScopeTests holds this scope to
// carrying no actor-typed member). A plain entity, not an aggregate — nothing here raises an event.
//
// What it deliberately does NOT hold: the raw lookup term. A phone or an email typed into a lookup is
// itself personal data, and writing it into an administrative log copies it somewhere with no reason to
// hold it. The matched account ids answer "who looked at whom"; the kind says how they were found.
public sealed class PlatformAdminLookupAudit : IPlatformGlobal
{
    public const int MaxOperatorLength = 256;

    public Guid Id { get; private set; }
    public string Operator { get; private set; } = string.Empty;
    public PlatformAdminLookupKind Kind { get; private set; }
    public int MatchCount { get; private set; }
    public Guid[] MatchedAccountIds { get; private set; } = [];
    public DateTimeOffset OccurredAtUtc { get; private set; }

    private PlatformAdminLookupAudit() { }

    public static PlatformAdminLookupAudit Record(
        string @operator,
        PlatformAdminLookupKind kind,
        IReadOnlyList<Guid> matchedAccountIds,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(@operator))
            throw new InvalidOperationException("platform.lookup_audit_operator_required");

        return new PlatformAdminLookupAudit
        {
            Id = Guid.NewGuid(),
            Operator = @operator.Length > MaxOperatorLength ? @operator[..MaxOperatorLength] : @operator,
            Kind = kind,
            MatchCount = matchedAccountIds.Count,
            MatchedAccountIds = [.. matchedAccountIds],
            OccurredAtUtc = now,
        };
    }
}
