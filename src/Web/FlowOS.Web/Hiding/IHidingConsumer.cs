// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Web.Hiding;

/// <summary>
/// A module's consumer of <c>SubjectHidingChanged</c> (DEC-139 item 3): it is the outbox handler that feeds the module's own local projection, and it can say whether that projection has been seeded by replay.
/// The one seeder replays the log for every consumer that is not seeded yet, and the one health check names those that still are not.
/// </summary>
public interface IHidingConsumer : IOutboxEventHandler
{
    /// <summary>The module this projection belongs to, as the health check and the logs name it.</summary>
    string Module { get; }

    Task<bool> IsSeededAsync(CancellationToken cancellationToken);

    Task MarkSeededAsync(CancellationToken cancellationToken);
}
