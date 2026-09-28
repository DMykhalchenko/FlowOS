// SPDX-License-Identifier: Apache-2.0
// Wires the browser's Page Lifecycle freeze/resume events to Blazor Server's built-in circuit
// pause/resume (#6475, follow-up to #6474). Traced against the actual shipped client
// (blazor.web.js, Microsoft.AspNetCore.App.Internal.Assets 10.0.8): the SignalR HubConnection
// already listens for `freeze` on `document`, but that listener only logs a warning — it never
// calls Blazor.pauseCircuit() itself. Left unwired, a frozen tab's WebSocket dies (observed
// within ~50ms of freeze — #6474) before the app ever pauses, so the drop is treated as an
// ordinary unplanned disconnect and goes through the plain reconnect() retry loop instead of the
// persisted-state resume path — which is what silently rebuilds a fresh circuit and discards
// in-progress UI state on unfreeze. Calling pauseCircuit() on freeze persists the circuit's
// render/application state server-side *before* the socket dies, so resumeCircuit() on unfreeze
// restores it instead of rebooting. window.Blazor is read only inside each handler, not at
// script-load time, matching circuit-reconnect.js — freeze can fire before blazor.web.js has run.
document.addEventListener('freeze', () => window.Blazor?.pauseCircuit());
document.addEventListener('resume', () => window.Blazor?.resumeCircuit());
