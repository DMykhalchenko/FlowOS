using FlowOS.Modules.Platform.Application.Privacy;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class RecordingPrivacyExportStore : IPrivacyExportStore
{
    private readonly Dictionary<string, byte[]> _stored = [];

    public List<string> Deleted { get; } = [];

    public Task PutAsync(string reference, byte[] content, CancellationToken cancellationToken = default)
    {
        _stored[reference] = content;
        return Task.CompletedTask;
    }

    public Task<byte[]?> GetAsync(string reference, CancellationToken cancellationToken = default)
        => Task.FromResult(_stored.GetValueOrDefault(reference));

    public Task DeleteAsync(string reference, CancellationToken cancellationToken = default)
    {
        Deleted.Add(reference);
        _stored.Remove(reference);
        return Task.CompletedTask;
    }
}
