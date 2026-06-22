---
name: verify
description: How to start the FlowOS dev server and take UI screenshots with Playwright. Load when verifying runtime behaviour, taking screenshots for a UI PR, or debugging visual issues. The Chrome DevTools MCP cannot reach localhost or LAN IPs — use Playwright instead.
---

# FlowOS — Runtime Verification & Screenshots

## Starting the dev server

Always set `ASPNETCORE_ENVIRONMENT=Development` — without it the app tries to write DataProtection keys to `/var/flowos` (no permission) and returns 500 on every request.

```bash
ASPNETCORE_ENVIRONMENT=Development \
ASPNETCORE_URLS="http://0.0.0.0:5000" \
  dotnet run --project /home/flowarch/githbub/dmykhalchenko/FlowOS/src/Web/FlowOS.Web/FlowOS.Web.csproj
```

Run in background when taking screenshots in the same session:

```bash
ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="http://0.0.0.0:5000" \
  dotnet run --project /abs/path/FlowOS.Web.csproj &
# Wait for build + startup (~15-20 s), then:
curl -s -o /dev/null -w "%{http_code}" http://192.168.50.117:5000/
```

The dev server reads `appsettings.Development.json` which overrides `DataProtection.KeyPath` to `.flowos/dp-keys` (relative, writable).

## Why not Chrome DevTools MCP

The `chrome-devtools-mcp` tools connect to a sandboxed Chromium instance that has **no network access** — every navigation returns `chrome-error://chromewebdata/`, including `localhost` and LAN IPs. Use **Playwright** instead; it spawns its own Chromium with full host-network access.

## Prerequisites

Playwright is provisioned by `flowos host provision`. Verify:

```bash
playwright --version   # 1.60+
```

If missing: `pip3 install playwright --break-system-packages && playwright install chromium`

## Login credentials

Default dev seed (from `DevAdminSeeder.cs`, overridable via `appsettings`):

| Setting | Value |
|---------|-------|
| Email | `dev-owner@flowos.local` |
| Password | `DevOwner!2026` |
| Role | `Host` (studio owner) |

> **Note**: `dev-owner@flowos.local` has no tenant/studio until the seeder runs or you register at `/account/register`. Admin UI (`/admin/*`) gates out without a tenant — use `/me/feed` to land in the student space.

## Screenshot template

```python
from playwright.sync_api import sync_playwright

SCREENSHOTS = [
    ("desktop-light", 1440, 900, "light"),
    ("desktop-dark",  1440, 900, "dark"),
    ("mobile-light",   390, 844, "light"),
    ("mobile-dark",    390, 844, "dark"),
]

def login(page):
    page.goto("http://192.168.50.117:5000/me/feed", wait_until="networkidle", timeout=15000)
    if "sign-in" in page.url:
        page.fill('input[name="Email"]', 'dev-owner@flowos.local')
        page.fill('input[name="Password"]', 'DevOwner!2026')
        page.click('button.signin-btn')
        page.wait_for_load_state("networkidle", timeout=12000)

with sync_playwright() as p:
    browser = p.chromium.launch(headless=True)
    for name, width, height, theme in SCREENSHOTS:
        page = browser.new_page(viewport={"width": width, "height": height})
        # Set theme cookie before first navigation
        page.goto("http://192.168.50.117:5000/", wait_until="domcontentloaded")
        page.evaluate(f"document.cookie='FlowTheme={theme}; path=/'")
        login(page)
        page.goto("http://192.168.50.117:5000/me/feed", wait_until="networkidle")
        page.screenshot(path=f".tmp/screen-{name}.png", full_page=False)
        page.close()
    browser.close()
```

Save to `.tmp/screen-<name>.png` (gitignored), send with `SendUserFile`.

## Checking the server LAN IP

```bash
ip addr show | grep "inet " | grep -v 127.0.0.1
# → 192.168.50.117/24
```

Use the LAN IP (not `localhost`) in Playwright scripts — even on the same machine it keeps the pattern consistent for remote agents on the LAN.
