// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Platform;

/// <summary>
/// Marker for aggregates that belong to the platform ITSELF — not to a tenant, and not to any actor.
/// The Privacy Policy and the Terms of Service are the founding case (#3540): one instrument serves
/// every tenant, and nobody owns it.
/// </summary>
/// <remarks>
/// <para><b>Why a third scope rather than one of the two that existed.</b> A <c>TenantId</c> would be
/// an outright defect — it would let a studio publish its own privacy policy over the platform's.
/// <see cref="IPlatformOwned"/> requires a <see cref="PlatformActorId"/>, which per ADR-0016 is a
/// PERSON; there is no system actor in BuildingBlocks, and a sentinel Guid would satisfy the guard
/// tests while lying about ownership. So the honest answer is that the scope was missing, not that one
/// of the two existing ones fits.</para>
///
/// <para><b>Why it declares no members, and why that is the point.</b> The two existing scopes are
/// recognisable by what they CARRY — a <c>TenantId</c>, a <c>PlatformActorId</c>. This one is
/// recognisable by what it carries NOTHING of, which no compiler can check: an aggregate that simply
/// forgets tenancy is, structurally, indistinguishable from one that renounced it deliberately. That
/// was the real defect #3554 names — <c>PlatformScopeInvariantTests</c> scans only
/// <c>IPlatformOwned</c> implementers, so the next aggregate to drop tenancy by accident would pass
/// all 405 architecture tests in exactly the same silence. The marker turns the silence into a
/// declaration, and <c>PlatformGlobalScopeTests</c> then holds it to it: an implementer that grows a
/// TenantId or an ActorId fails, because it has stopped being what it said it was.</para>
///
/// <para>Adding a member here would defeat that — it would make this a scope with an owner, which is
/// the thing it exists to be the absence of. Guarded.</para>
/// </remarks>
public interface IPlatformGlobal;
