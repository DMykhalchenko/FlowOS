namespace FlowOS.UI.E2E.Tests.Infrastructure;

public static class TouchTargetHelper
{
    private const int MinTargetPx = 44;

    // The hit area is measured, not the box (#11475): a key may draw 36px and reach 44px through an invisible ::after
    // (the shell wordmark, DEC-334), so each target is scrolled to the centre and four points 21.5px from its centre are
    // hit-tested. Three kinds are skipped, as WCAG 2.5.8 does: what is not drawn (a closed sheet is `visibility: hidden`
    // and `inert`), a link inside a sentence, and the skip link while it waits off-canvas for keyboard focus.
    public static async Task AssertAllTargetsMeetMinimumAsync(IPage page)
    {
        var violations = await page.EvaluateAsync<string[]>(@"(min) => {
            const sel = [
                'button:not([hidden]):not([disabled])',
                'a[href]:not([hidden])',
                'input:not([type=hidden]):not([hidden])',
                'select:not([hidden])',
                'textarea:not([hidden])',
                '[role=""button""]:not([hidden])',
                '[role=""link""]:not([hidden])',
            ].join(',');
            const half = (min - 1) / 2;

            const drawn = el => {
                if (el.closest('[inert], [aria-hidden=""true""]')) return false;
                if (getComputedStyle(el).visibility !== 'visible') return false;
                const r = el.getBoundingClientRect();
                return r.width > 0 && r.height > 0;
            };
            const offCanvas = el => {
                const r = el.getBoundingClientRect();
                return r.right <= 0 || r.left >= document.documentElement.clientWidth;
            };
            const inSentence = el => {
                if (el.tagName !== 'A' || getComputedStyle(el).display !== 'inline') return false;
                const parent = el.parentElement;
                if (!parent) return false;
                const own = (el.textContent || '').trim().length;
                return (parent.textContent || '').trim().length > own;
            };
            const hits = (el, x, y) => {
                if (x < 0 || y < 0 || x >= innerWidth || y >= innerHeight) return null;
                const at = document.elementFromPoint(x, y);
                return at !== null && (at === el || el.contains(at));
            };
            const label = el => {
                const name = ((el.textContent || '').trim() || el.getAttribute('aria-label') || el.getAttribute('title') || '').trim().substring(0, 40);
                const where = `.${[...el.classList].join('.')}${el.getAttribute('href') ? ` ${el.getAttribute('href')}` : ''}`;
                return `${name} [${where}]`;
            };

            const out = [];
            for (const el of document.querySelectorAll(sel)) {
                if (!drawn(el) || offCanvas(el) || inSentence(el)) continue;
                el.scrollIntoView({ block: 'center', inline: 'nearest' });
                const r = el.getBoundingClientRect();
                const cx = r.left + r.width / 2, cy = r.top + r.height / 2;
                const tag = `${el.tagName.toLowerCase()} ${r.width.toFixed(0)}x${r.height.toFixed(0)}px`;
                if (hits(el, cx, cy) !== true) {
                    if (r.width < min || r.height < min) out.push(`${tag} (covered at its centre) — ${label(el)}`);
                    continue;
                }
                const probes = { top: [cx, cy - half], bottom: [cx, cy + half], left: [cx - half, cy], right: [cx + half, cy] };
                const missed = Object.entries(probes).filter(([, [x, y]]) => hits(el, x, y) === false).map(([side]) => side);
                if (missed.length > 0) out.push(`${tag}, hit area short at ${missed.join('/')} — ${label(el)}`);
            }
            window.scrollTo(0, 0);
            return out;
        }", MinTargetPx);

        Assert.True(violations.Length == 0,
            $"Touch target violations on {page.Url} (minimum {MinTargetPx}px hit area):\n" +
            string.Join("\n", violations));
    }
}
