# The JavaScript of the UI — host files and modules of the UI (net11 task 1.4)

Trace ID: TRC-PLAN-NET11-HYBRID-001

Task 1.4 of [`docs/planning/milestone-net11-blazor-hybrid.md`](../planning/milestone-net11-blazor-hybrid.md) §6 (issue #11828, stack of three). The UI is to leave the host for a Razor class library (ADR-0033), and `src/Web/FlowOS.Web/wwwroot/js` holds 71 files that have to go one way or the other. This page says which way, how it is held, and what is still to do. The full table is the manifest, [`ui-js-classification.txt`](../../tests/Architecture/FlowOS.Tests.Architecture/Web/Baselines/ui-js-classification.txt): one line per file, `name | class | shell | what it is`.

## The three classes

| Class | Files | Rule |
|---|---|---|
| `host` | 38 | Loaded by a `<script src>` in a razor file: the document of the host (`App.razor`) or a public page (`Home`, `FeedbackPage`, `ConversionFormPage`). Classic scripts that run on every page — theme, consent, GTM, the install prompt, the service worker registration, the circuit reconnect, the landing-page behaviour. They stay with the host: the native shell has its own `index.html` and does not load them. |
| `module` | 32 | Imported as an ES module by the component or C# class that uses it (`OptionalJsModule.ImportAsync`, or a quoted `./js/<name>.js`). The calendar, the swipes, the focus helpers, the sheets. They travel with the UI as static web assets of the library. |
| `outside` | 1 | `offline.js`: named by no razor or C# file; `wwwroot/offline.html` and the service worker load it. |

The `shell` column says, for a module, whether a native webview runs it unchanged (`yes`) or whether it is a browser-tab feature the shell replaces (`web-only`). Two modules are `web-only`:

- `poster-print` — `window.print` of the A5 poster; a native webview has no print window.
- `share` — `navigator.share` with a clipboard fallback; the shell shares natively (the plan's `IShareService`, task 1.3).

## What holds it

`UiJsClassificationGuardTests` (`tests/Architecture/.../Web/`) reads the manifest and the code and fails when:

- a file in `wwwroot/js` has no line, or a line has no file;
- a file is loaded another way than its line says (a module that gains a `<script src>` is a host file now and cannot travel with its component; a host file that a component imports cannot stay behind);
- one file is both a script and an imported module;
- a line has an unknown class, a `shell` value that does not fit its class, or no description.

## What is left of task 1.4

1. **Layer 1 (this change).** The classification, held by the manifest and the guard. No behaviour changes.
2. **Layer 2.** Of the eight C# classes that touch the JS runtime, two were already behind an interface (`DraftStore`, `OfflineSnapshotStore`), one uses none (`AttributionCookie`) and one is the module-import helper itself (`OptionalJsModule`); the rest are behind `IAttributionReader` (`AttributionInterop`, `MembershipPurchaseClient`), `IViewportProbe` (`DeskViewport`, now `JsViewportProbe`) and `IPushAskDeviceState` (`PushAskPrompt`). The physical move of the 38 host files is not done: it renames 140 references and public URLs for no gain before the library exists; the modules move with task 1.6.
3. **Layer 3.** The two `web-only` modules (`share`, `poster-print`) are held as a seam, not an interface: about 25 components import `share` for their own flows, and every one of them already asks for it by name through `OptionalJsModule`, where a failed load is a warning and the component goes on. A shell therefore supplies a file of the same name with the same exports, recorded in [`ui-js-web-only-contract.txt`](../../tests/Architecture/FlowOS.Tests.Architecture/Web/Baselines/ui-js-web-only-contract.txt). `UiJsClassificationGuardTests` fails when a web-only module is named by a path or a script tag instead of by name, or when its exports and the contract differ. An `IShareService` over those 25 call sites stays available if the shell needs more than a file of the same name; nothing in this task needs it.

`BL0016` (a JS call without a `try/catch`, SDK 11 only) is dealt with call site by call site since #11152: a `try/catch`, or, where the call goes through a store's own `TryAsync`, an `.editorconfig` entry or a `#pragma` with the reason beside it. Layer 3 re-reads that list against the SDK 11 build, since the plan's 92 is a count from the audit and not one taken here.

## Recount

The inventory script recounts the same split (`pwsh scripts/tooling/ui-rcl-inventory.ps1`); the guard is what keeps the manifest true between recounts.
