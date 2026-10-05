// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.BuildingBlocks.Application.Releases;

/// <summary>
/// A declared <b>release flag</b> (#6980): a default-off toggle that lets unfinished user-visible
/// behaviour be merged to <c>main</c> and promoted while staying dark, until its owner flips it on.
/// It is the mechanism the delivery policy relies on — <c>docs/process/feature-flags.md</c>
/// (TRC-PROC-FEATURE-FLAGS-001) — and is deliberately distinct from the other runtime gates:
/// <list type="bullet">
/// <item><see cref="FlowOS.BuildingBlocks.Application.Entitlements.IProEntitlementQuery"/> gates a
/// <i>finished</i> capability by paid plan;</item>
/// <item><c>ExternalCapability</c> / <c>IProviderCapabilityRegistry</c> gates a provider integration by
/// per-tenant licensing;</item>
/// <item>a release flag answers only: <i>is this behaviour finished and verified enough to be seen?</i></item>
/// </list>
/// A release flag is platform/global — it hides unfinished code for everyone until the work is complete.
/// If a flag ever needs tenant scope it reuses the tenant-scoped capability pattern, not this one.
///
/// <para>Declaring a flag records, in code, its <see cref="Owner"/> (who decides when it flips) and a
/// <see cref="RemovalDeadline"/> (a date, not "later" — a flag with no removal date is debt with no
/// creditor). The lifecycle — introduce (default-off) → enable → remove-by-deadline — is enforced by the
/// registry guards over <see cref="ReleaseFlags.All"/>.</para>
///
/// <para>This is a plain <c>sealed class</c> with a validating constructor and no copy path — deliberately
/// neither the convention's default <c>readonly record struct</c> for a value object nor a <c>record</c>.
/// Both would reopen the one promise the type exists to keep ("a malformed flag cannot be declared"): a
/// struct's <c>default(ReleaseFlag)</c> would skip the constructor, and a record's <c>with</c> expression
/// would clone past it. A sealed class with no parameterless constructor and no <c>with</c> is the only
/// shape where every instance has run the validation below.</para>
/// </summary>
public sealed partial class ReleaseFlag
{
    /// <summary>The behaviour this flag gates, named <c>Release.&lt;Area&gt;.&lt;Behaviour&gt;</c> and
    /// reading true-when-visible — e.g. <c>Release.Scheduling.RecurringSlots</c>.</summary>
    public string Name { get; }

    /// <summary>Who decides when the flag flips on and who removes it by the deadline.</summary>
    public string Owner { get; }

    /// <summary>The date by which the flag — and its now-dead off-branch — must be removed once enabled.
    /// The registry guard fails the build after this date, so a flag left in past its deadline cannot
    /// decay silently into a dead mechanism.</summary>
    public DateOnly RemovalDeadline { get; }

    /// <summary>What user-visible behaviour the flag keeps dark until it is done.</summary>
    public string Purpose { get; }

    public ReleaseFlag(string name, string owner, DateOnly removalDeadline, string purpose)
    {
        if (string.IsNullOrWhiteSpace(name) || !NamePattern().IsMatch(name))
            throw new InvalidOperationException("release.flag.name_invalid");
        if (string.IsNullOrWhiteSpace(owner))
            throw new InvalidOperationException("release.flag.owner_required");
        if (string.IsNullOrWhiteSpace(purpose))
            throw new InvalidOperationException("release.flag.purpose_required");

        Name = name;
        Owner = owner;
        RemovalDeadline = removalDeadline;
        Purpose = purpose;
    }

    /// <summary>The configuration key the flag is read from — the dotted <see cref="Name"/> rewritten to
    /// the configuration section separator, e.g. <c>Release:Scheduling:RecurringSlots</c>. A key absent
    /// from configuration means the flag is off (default-off).</summary>
    public string ConfigKey => Name.Replace('.', ':');

    public override string ToString() => Name;

    [GeneratedRegex(@"^Release\.[A-Za-z0-9]+\.[A-Za-z0-9]+$")]
    private static partial Regex NamePattern();
}
