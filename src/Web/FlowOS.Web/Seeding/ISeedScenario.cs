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
}
