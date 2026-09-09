// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Seeding;

/// <summary>
/// A named, idempotent seed setup. Scenarios provision data through application commands /
/// domain factories + repositories — never raw SQL — and skip if their marker already exists.
/// </summary>
internal interface ISeedScenario
{
    string Name { get; }

    Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken);

    /// <summary>
    /// #5353 — when <c>true</c>, a failure in this scenario aborts the whole seed run (and therefore
    /// startup) instead of being logged and swallowed. Default <c>false</c> preserves the ordinary
    /// resilience: most scenarios are independent fixtures where one failing should not stop the rest
    /// from seeding. Opt in only for a scenario whose own failure means the profile that named it
    /// explicitly cannot deliver what it promised (see <see cref="ReferenceSyntezScenario"/>) — a
    /// silent partial result there is worse than a loud boot failure.
    /// </summary>
    bool FailFast => false;
}
