// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeSignedArtifactStore : ISignedArtifactStore
{
    private readonly Dictionary<string, byte[]> _stored = [];

    public IReadOnlyDictionary<string, byte[]> Stored => _stored;

    public Task PutAsync(string reference, byte[] content, CancellationToken cancellationToken = default)
    {
        _stored[reference] = content;
        return Task.CompletedTask;
    }

    public Task<byte[]?> GetAsync(string reference, CancellationToken cancellationToken = default)
        => Task.FromResult(_stored.TryGetValue(reference, out var content) ? content : null);
}
