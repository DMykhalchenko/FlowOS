using Microsoft.JSInterop;

namespace FlowOS.Tests.Component;

// #8103 — the browser as bUnit sees it, except that the import of one module "fails to load" (a versioned asset gone after a deploy, a network error).
// bUnit refuses to script a failing import through Setup<IJSObjectReference>, so the runtime is wrapped: everything else goes to bUnit's own.
internal sealed class FailingImportJsRuntime(IJSRuntime inner, string module) : IJSRuntime
{
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        => identifier == "import" && args is [string path, ..] && path.Contains($"{module}.js")
            ? throw new JSException("Importing a module script failed.")
            : inner.InvokeAsync<TValue>(identifier, cancellationToken, args);
}
