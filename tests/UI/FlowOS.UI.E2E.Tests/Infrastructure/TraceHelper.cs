namespace FlowOS.UI.E2E.Tests.Infrastructure;

/// <summary>
/// Playwright trace helper — starts tracing on a context and saves the zip to
/// <c>playwright-traces/</c> only when the test fails.
///
/// Recommended usage:
/// <code>
/// await TraceHelper.RunAsync(context, nameof(MyTest), profile, async () =>
/// {
///     var page = await context.NewPageAsync();
///     // ... test body
/// });
/// </code>
///
/// The output directory can be overridden with <c>FLOWOS_E2E_TRACE_DIR</c>.
/// </summary>
public static class TraceHelper
{
    private static string TraceDir =>
        Environment.GetEnvironmentVariable("FLOWOS_E2E_TRACE_DIR")
        ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "playwright-traces"));

    /// <summary>
    /// Runs <paramref name="test"/> with tracing active on <paramref name="context"/>.
    /// On success the trace is discarded. On any exception the trace zip is saved to
    /// <c>playwright-traces/{name}-{profile}-{timestamp}.zip</c> and the exception is rethrown.
    /// </summary>
    public static async Task RunAsync(
        IBrowserContext context,
        string name,
        BrowserProfile profile,
        Func<Task> test)
    {
        await context.Tracing.StartAsync(new()
        {
            Screenshots = true,
            Snapshots = true,
            Sources = true,
        });

        Exception? failure = null;
        try
        {
            await test();
        }
        catch (Exception ex)
        {
            failure = ex;
            throw;
        }
        finally
        {
            if (failure is not null)
                await SaveAsync(context, name, profile);
            else
                await context.Tracing.StopAsync(new());
        }
    }

    /// <summary>Stops the active trace and saves it. Call from a <c>catch</c> block.</summary>
    public static async Task SaveAsync(IBrowserContext context, string name, BrowserProfile profile)
    {
        Directory.CreateDirectory(TraceDir);
        var timestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss");
        var path = Path.Combine(TraceDir, $"{name}-{profile}-{timestamp}.zip".ToLowerInvariant());
        await context.Tracing.StopAsync(new() { Path = path });
    }
}
