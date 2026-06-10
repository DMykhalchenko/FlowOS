using Deque.AxeCore.Playwright;

namespace FlowOS.UI.E2E.Tests.Infrastructure;

public static class AxeHelper
{
    public static async Task AssertNoWcagViolationsAsync(IPage page)
    {
        var results = await page.RunAxe();
        var violations = results.Violations
            .Where(v => v.Impact is "critical" or "serious")
            .ToArray();

        if (violations.Length == 0) return;

        var details = string.Join("\n  ", violations.Select(v =>
            $"[{v.Impact}] {v.Id}: {v.Description} (nodes: {v.Nodes.Length})"));
        Assert.Fail($"WCAG AA violations on {page.Url}:\n  {details}");
    }
}
