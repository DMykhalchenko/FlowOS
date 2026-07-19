using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #2933 — the crop hands the framed image back to .NET as base64 over JS interop, and an interop RESULT
/// travels the same SignalR pipe as any other client→server message. ASP.NET Core caps that at 32 KB by
/// default, which no photograph clears.
///
/// What that failure LOOKS like is why it needs a test: the result is silently dropped, `InvokeAsync` never
/// completes, `_applying` stays true, and the confirm key is disabled for ever — no exception, nothing in
/// the log, no failing assertion anywhere. Every unit test passed, every screenshot showed a correct
/// editor, and the feature could not store a single photo on ANY of its four surfaces. It was found by
/// pressing the key against a live server, which is the only thing that could have found it.
///
/// So the invariant is stated here instead of trusted: <b>the pipe must fit what the control permits.</b>
/// `FlowUpload.MaxBytes` defaults to 5 MB, base64 costs 4/3, and a limit below that product is a control
/// that accepts an image it can never deliver.
/// </summary>
public sealed class CropInteropMessageSizeTests
{
    private const long FlowUploadMaxBytes = 5 * 1024 * 1024;

    [Fact]
    public void TheBlazorHub_AcceptsAMessageAsLargeAsTheLargestCropFlowUploadWillAllow()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var scope = factory.Services.CreateScope();

        // ComponentHub is internal to the framework, so the options are reached by its closed generic
        // rather than by naming the type. Resolving it also proves the app actually configured it — a
        // `Configure` call on the wrong hub type would compile and silently change nothing.
        var hubType = typeof(Microsoft.AspNetCore.Components.Server.CircuitOptions).Assembly
            .GetType("Microsoft.AspNetCore.Components.Server.ComponentHub");
        Assert.NotNull(hubType);

        // Reflection, not `dynamic`: the runtime binder refuses a member on an INTERNAL closed generic,
        // which is what `HubOptions<ComponentHub>` is.
        var optionsType = typeof(IOptions<>).MakeGenericType(typeof(HubOptions<>).MakeGenericType(hubType!));
        var options = scope.ServiceProvider.GetRequiredService(optionsType);
        var value = optionsType.GetProperty(nameof(IOptions<HubOptions>.Value))!.GetValue(options);
        var configured = (long?)typeof(HubOptions)
            .GetProperty(nameof(HubOptions.MaximumReceiveMessageSize))!.GetValue(value);

        var largestCrop = (long)(FlowUploadMaxBytes * 4 / 3);
        Assert.NotNull(configured);
        Assert.True(configured >= largestCrop,
            $"The Blazor hub accepts at most {configured} bytes, but FlowUpload permits a {FlowUploadMaxBytes}-byte " +
            $"crop, which is ~{largestCrop} bytes as base64. Anything larger is dropped in silence: the interop " +
            "result never arrives, the confirm key stays disabled, and nothing anywhere reports a failure.");
    }
}
