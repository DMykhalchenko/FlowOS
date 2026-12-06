// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Relationships;

namespace FlowOS.Tests.Component;

// The default for every page that hosts EventDetail: a class with no series (#12147 layer 20).
internal sealed class EmptySeriesDatesClient : ISeriesDatesClient
{
    public Task<IReadOnlyList<SeriesDateRow>> GetAsync(Guid slotId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SeriesDateRow>>([]);
}
