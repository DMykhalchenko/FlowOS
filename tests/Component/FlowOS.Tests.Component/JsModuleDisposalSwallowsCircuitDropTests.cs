using System.Reflection;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.JSInterop;
using Xunit;

namespace FlowOS.Tests.Component;

// FlowOS#5875 — DisposeAsync must swallow JSDisconnectedException from EVERY interop call it makes on
// teardown, not only the first. The exact reported shape: the leading interop call (unobserve/dispose
// on a child handle) succeeds, and the circuit drops only AFTER — so it is specifically the module
// reference's own DisposeAsync that throws, the call OptionPicker.razor left outside its try, which
// escaped as an "Unhandled exception in circuit" Error log and fired flowos-prod-app-errors on a
// harmless disconnect (flowos-ops#2022). The fake below only throws from DisposeAsync — not from
// InvokeAsync — on purpose: a fake that throws on every call would still pass even if the fix deleted
// the module's DisposeAsync call entirely, since the leading InvokeAsync would already have short-
// circuited to the catch first. No bUnit render is needed here: these DisposeAsync methods only read
// a private module field, so a hand-rolled IJSObjectReference substituted via reflection reproduces
// the circuit-drop directly.
public sealed class JsModuleDisposalSwallowsCircuitDropTests
{
    private sealed class ThrowsOnDisposeJsModule : IJSObjectReference
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
            => ValueTask.FromResult(default(TValue)!);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
            => ValueTask.FromResult(default(TValue)!);

        public ValueTask DisposeAsync() => throw new JSDisconnectedException("circuit already gone");
    }

    private static void SetPrivateField(object instance, string fieldName, object? value)
    {
        var field = instance.GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException($"{instance.GetType()} has no private field '{fieldName}'.");
        field.SetValue(instance, value);
    }

    [Fact]
    public async Task OptionPicker_DisposeAsync_SwallowsDisconnectFromModuleTeardown()
    {
        var picker = new OptionPicker<string>();
        SetPrivateField(picker, "_module", new ThrowsOnDisposeJsModule());

        await picker.DisposeAsync();
    }

    [Theory]
    [InlineData(typeof(PlatformContentPublicPage))]
    [InlineData(typeof(PublicContentPage))]
    [InlineData(typeof(PractitionerPublicProfilePage))]
    public async Task SharePage_DisposeAsync_SwallowsDisconnectFromShareModuleTeardown(Type pageType)
    {
        var page = (IAsyncDisposable)Activator.CreateInstance(pageType)!;
        SetPrivateField(page, "_shareModule", new ThrowsOnDisposeJsModule());

        await page.DisposeAsync();
    }

    [Fact]
    public async Task PublicCalendarFeedSettingsBody_DisposeAsync_SwallowsDisconnectFromShareModuleTeardown()
    {
        var body = new PublicCalendarFeedSettingsBody();
        SetPrivateField(body, "_shareModule", new ThrowsOnDisposeJsModule());

        await body.DisposeAsync();
    }
}
