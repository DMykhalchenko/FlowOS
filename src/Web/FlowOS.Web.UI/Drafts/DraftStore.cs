// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace FlowOS.Web.Drafts;

public sealed class DraftStore(IJSRuntime js, ILogger<DraftStore> logger) : IDraftStore
{
    public string FieldKey(Guid actorId, string screen, string obj) => $"flowos.draft:{actorId}|{screen}|{obj}";

    public async ValueTask<string?> LoadAsync(Guid actorId, string screen, string obj)
    {
        var result = await TryAsync(() => js.InvokeAsync<string?>("flowosDrafts.get", FieldKey(actorId, screen, obj)));
        return string.IsNullOrEmpty(result) ? null : result;
    }

    public async ValueTask<bool> SaveAsync(Guid actorId, string screen, string obj, string value, DraftFieldAttributes field) =>
        await TryAsync(() => js.InvokeAsync<bool>("flowosDrafts.set", FieldKey(actorId, screen, obj), value,
            new { type = field.Type, autocomplete = field.Autocomplete, name = field.Name }));

    public async ValueTask ClearAsync(Guid actorId, string screen, string obj) =>
        await TryAsync(() => js.InvokeAsync<bool>("flowosDrafts.remove", FieldKey(actorId, screen, obj)));

    // A draft is a convenience, never a reason to take a circuit down: before the browser is there (prerender), after it is gone, or when the
    // script failed to load, there is simply no draft.
    private async ValueTask<T?> TryAsync<T>(Func<ValueTask<T>> call)
    {
        try
        {
            return await call();
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSDisconnectedException or OperationCanceledException or ObjectDisposedException)
        {
            return default;
        }
        catch (JSException ex)
        {
            logger.LogWarning(ex, "The draft store could not be reached; continuing without a draft.");
            return default;
        }
    }
}
