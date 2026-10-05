using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// Guards the third scope, named in #3554 / DEC-075: <see cref="IPlatformGlobal"/> — an aggregate that
/// belongs to the platform itself, to no tenant and to no actor.
///
/// The other two scopes are recognisable by what they carry. This one is recognisable by what it carries
/// NOTHING of, and an aggregate that simply FORGOT tenancy looks exactly like one that renounced it —
/// which is the hole this file closes. Before it, <c>PlatformScopeInvariantTests</c> scanned only
/// <c>IPlatformOwned</c> implementers, so a new aggregate could drop its <c>TenantId</c> by accident and
/// every architecture test would stay green, in the same silence that let <c>StudentStudioEdge</c> carry
/// a TenantId for a year (#2387).
/// </summary>
public sealed class PlatformGlobalScopeTests
{
    private static List<Type> PlatformGlobalAggregates()
    {
        var types = ScopeMemberScan.Implementations<IPlatformGlobal>();

        // The assertion that makes every other assertion in this file mean something (#2387): an empty
        // set satisfies "no violations" perfectly, and a scan that stopped scanning reports exactly that.
        Assert.True(types.Count > 0,
            "Found NO IPlatformGlobal aggregates to check — the scan is not scanning, and every guard "
            + "below is passing over an empty set (#2387).");
        return types;
    }

    [Fact]
    public void PlatformGlobal_Aggregates_MustNotCarry_ATenantId()
    {
        var violations = PlatformGlobalAggregates()
            .Select(t => (Type: t, Carriers: ScopeMemberScan.MembersOfType<TenantId>(t)))
            .Where(x => x.Carriers.Count > 0)
            .ToList();

        Assert.True(violations.Count == 0,
            "A platform-global aggregate must not carry a TenantId — one instrument serves every tenant, "
            + "and a tenant-scoped one lets a studio publish its own over the platform's. Naming the "
            + "property something else does not make it not a TenantId:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, violations.Select(v => $"  - {v.Type.FullName}: {string.Join(", ", v.Carriers)}")));
    }

    // Ratified DEC-142. The guard's own reasoning (an ActorId means an owner) is right for a
    // SCOPE-DEFINING actor reference; ResolvedBy is an AUDIT-ATTRIBUTION reference — which operator last
    // acted on a platform-global object, nullable, unresolved-by-default — not an ownership reference.
    // FeedbackSubmission/ConversionLead do not belong to whoever happens to resolve them: the durable
    // record of who acted is the OperatorAuditEntry each Resolve command already writes (ADR-0022); this
    // field is a denormalized read convenience, not a second system of record. OperatorAuditEntry itself
    // sidesteps the same tension by being IPlatformOwned (the row IS the operator's action), which does
    // not fit here.
    //
    // This is deliberately a NAMED, per-member allowlist — not "any nullable PlatformActorId is exempt" —
    // because a blanket rule would swallow a genuine ownership mistake the moment someone declares a
    // PlatformActorId? for the wrong reason. Every entry names the exact member, not the whole type, so
    // any OTHER PlatformActorId this type might grow later still trips the guard, and cites a tracking
    // issue — the same discipline OrphanedHandlerGuardTests.KnownOrphans already applies to its own
    // allowlist. AuditAttributionExceptions_MustBeNullable below is what keeps this list from becoming a
    // name-based bypass for a mandatory (non-nullable) owner field wearing an exception entry as cover.
    private static readonly HashSet<(string Type, string Member)> DeclaredAuditAttributionExceptions = new()
    {
        ("FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmission", "ResolvedBy"), // #6022, DEC-142
        ("FlowOS.Modules.Platform.Domain.Conversion.ConversionLead", "ResolvedBy"), // #6022, DEC-142
        // DEC-160: not operator audit like the two above — a submitter REACH-BACK reference (the sole,
        // functional record of an opt-in submitter to notify, #6975/#6977). Rides this same mechanism
        // (nullable, non-ownership PlatformActorId on an IPlatformGlobal aggregate) under its own decision,
        // not under DEC-142, whose "denormalized audit convenience" reasoning does not reach this case.
        ("FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmission", "SubmittedBy"), // #6975, DEC-160
    };

    [Fact]
    public void PlatformGlobal_Aggregates_MustNotCarry_AnActorId()
    {
        var violations = PlatformGlobalAggregates()
            .Select(t => (Type: t, Carriers: ScopeMemberScan.MembersOfType<PlatformActorId>(t)
                .Where(m => !DeclaredAuditAttributionExceptions.Contains((t.FullName!, m)))
                .ToList()))
            .Where(x => x.Carriers.Count > 0)
            .ToList();

        // The half a TenantId check alone would miss. An ActorId is a PERSON (ADR-0016), so an aggregate
        // that grows one has an owner — it is IPlatformOwned wearing the wrong marker, and the sentinel
        // Guid that #3540 refused to invent is exactly how it would arrive. (A named, tracked exception
        // above is not an owner — see the comment on DeclaredAuditAttributionExceptions.)
        Assert.True(violations.Count == 0,
            "A platform-global aggregate must not carry a PlatformActorId — an actor is a person "
            + "(ADR-0016), so carrying one makes it platform-OWNED, not platform-global:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, violations.Select(v => $"  - {v.Type.FullName}: {string.Join(", ", v.Carriers)}")));
    }

    [Fact]
    public void AuditAttributionExceptions_MustBeNullable()
    {
        // The one mechanical fact that distinguishes "audit attribution" from "ownership wearing an
        // allowlist entry as camouflage" (DEC-142): an owner field cannot legitimately be optional, so
        // every declared exception must name a PlatformActorId? member, never a bare PlatformActorId.
        var violations = DeclaredAuditAttributionExceptions
            .Where(entry =>
            {
                var type = ScopeMemberScan.FlowOsAssemblies
                    .SelectMany(a => { try { return a.GetTypes(); } catch { return []; } })
                    .FirstOrDefault(t => t.FullName == entry.Type);
                return type is null || !ScopeMemberScan.IsNullableMember<PlatformActorId>(type, entry.Member);
            })
            .ToList();

        Assert.True(violations.Count == 0,
            "Every DeclaredAuditAttributionExceptions entry must name a PlatformActorId? (nullable) "
            + "member — a mandatory PlatformActorId is a scope-defining reference and belongs to "
            + "IPlatformOwned, not to this allowlist:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, violations.Select(v => $"  - {v.Type}.{v.Member}")));
    }

    [Fact]
    public void PlatformGlobal_Aggregates_MustNotAlsoClaim_AnotherScope()
    {
        var violations = PlatformGlobalAggregates()
            .Where(t => typeof(ITenantOwned).IsAssignableFrom(t) || typeof(IPlatformOwned).IsAssignableFrom(t))
            .ToList();

        Assert.True(violations.Count == 0,
            "The three scopes are exclusive: an aggregate belongs to a tenant, to an actor, or to the "
            + "platform itself. Claiming two is a design that has not decided:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, violations.Select(t => $"  - {t.FullName}")));
    }

    [Fact]
    public void IPlatformGlobal_DeclaresNoMembers()
    {
        // A member here would give the scope an owner, which is the thing it exists to be the absence of
        // — and it would do so silently, since every implementer would simply gain the member. The two
        // guards above are written against the marker MEANING nothing is carried; this holds it to that.
        var members = typeof(IPlatformGlobal).GetMembers();

        Assert.True(members.Length == 0,
            "IPlatformGlobal must stay a pure marker — it means 'owned by nobody', so a member on it is a "
            + "contradiction. Declared: " + string.Join(", ", members.Select(m => m.Name)));
    }
}
