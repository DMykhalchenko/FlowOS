namespace FlowOS.UI.E2E.Tests.Infrastructure;

public static class TouchTargetHelper
{
    private const int MinTargetPx = 44;

    public static async Task AssertAllTargetsMeetMinimumAsync(IPage page)
    {
        var violations = await page.EvaluateAsync<string[]>(@"() => {
            const sel = [
                'button:not([hidden]):not([disabled])',
                'a[href]:not([hidden])',
                'input:not([type=hidden]):not([hidden])',
                'select:not([hidden])',
                'textarea:not([hidden])',
                '[role=""button""]:not([hidden])',
                '[role=""link""]:not([hidden])',
            ].join(',');

            return [...document.querySelectorAll(sel)]
                .filter(el => {
                    const r = el.getBoundingClientRect();
                    return r.width > 0 && r.height > 0 && (r.height < 44 || r.width < 44);
                })
                .map(el => {
                    const r = el.getBoundingClientRect();
                    const label = (el.textContent || el.getAttribute('aria-label') || el.getAttribute('title') || '').trim().substring(0, 40);
                    return `${el.tagName.toLowerCase()} ${r.width.toFixed(0)}x${r.height.toFixed(0)}px — ${label}`;
                });
        }");

        Assert.True(violations.Length == 0,
            $"Touch target violations on {page.Url} (minimum {MinTargetPx}px):\n" +
            string.Join("\n", violations));
    }
}
