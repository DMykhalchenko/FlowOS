// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Releases;

/// <summary>
/// The single injected read path for release-flag state (#6980), usable from both the Web and the
/// Application layer — it lives in BuildingBlocks, the one project every module already depends on, the
/// same placement as <see cref="FlowOS.BuildingBlocks.Application.Entitlements.IProEntitlementQuery"/>.
///
/// <para>The read is <b>synchronous and global</b>, on purpose: a release flag is in-memory
/// configuration, not a tenant- or subject-scoped query against a store, so it carries no
/// <c>CancellationToken</c> and no scope argument. That shape is itself how a reader tells a release flag
/// apart from <c>IsProAsync</c> (paid-plan, async, actor-scoped) and the provider capability registry
/// (per-tenant licensing, async). A flag not declared and enabled in configuration reads
/// <see langword="false"/> — default-off.</para>
/// </summary>
public interface IReleaseFlagGate
{
    /// <summary>Is the behaviour behind <paramref name="flag"/> enabled? <see langword="false"/> unless
    /// the flag's configuration key is explicitly set on — unfinished code stays dark by default.</summary>
    bool IsEnabled(ReleaseFlag flag);
}
