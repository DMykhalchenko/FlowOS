// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>Names the actors that are not people — the platform's own service accounts.</summary>
/// <remarks>
/// <para><b>Why this exists at all (#5423).</b> <see cref="IPlatformOwned"/>'s contract says a
/// <see cref="PlatformActorId"/> is, per ADR-0016, a PERSON. Production contradicts that: the E2E
/// harness account, the operator account and the account behind the public contact address each carry
/// an ordinary <c>StudentProfile</c> and <c>PractitionerProfile</c>, so every surface that lists
/// people lists them. Nothing marked them as internal, so nothing could exclude them.</para>
///
/// <para><b>Why a marker and not a naming rule.</b> "Looks like a service address" is not what makes
/// an account internal, and on this platform it is measurably wrong: <c>syntez@flowos.in.ua</c> is the
/// reference studio's host — a real person at the same domain. A filter on the address would hide
/// them, which is the shortcut this design exists to refuse. The marker says what is true, survives a
/// renamed mailbox, and cannot catch a person who happens to share a domain.</para>
///
/// <para><b>Why a port in BuildingBlocks rather than a property the queries read.</b> The marker's
/// home is the ACCOUNT, which is Platform's aggregate — and neither Practitioner nor Relationships
/// references Platform at any layer (nor may they). BuildingBlocks is the one project all three share,
/// and a cross-cutting contract is what it is for; <see cref="Entitlements.IProEntitlementQuery"/> is
/// the same shape for the same reason. This adds no edge to the module dependency graph.</para>
///
/// <para><b>Why the whole set rather than a per-row predicate.</b> The caller filters IN THE DATABASE
/// — <c>ActorId</c> is a plain scalar column, so <c>!internalIds.Contains(p.ActorId)</c> translates to
/// SQL. Filtering after the query would repeat the candidate-window under-fill the practitioners spec
/// already records against <c>GetListableStudiosAsync</c> (#3610): a page would silently return fewer
/// rows than its take, and a "load more" would look like the end of the list. The set is a handful of
/// rows and is read behind a filtered index.</para>
///
/// <para>An empty result is the ordinary answer on a stand with no service accounts, never a failure.</para>
/// </remarks>
public interface IInternalActorDirectory
{
    Task<IReadOnlyCollection<PlatformActorId>> GetInternalActorIdsAsync(CancellationToken cancellationToken);
}
