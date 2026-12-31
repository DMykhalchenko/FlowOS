// SPDX-License-Identifier: Apache-2.0
// The city of the catalogue, a file of its own so that the app loads it too (#13973).
// #10923 — the city a guest chose in the catalogue, kept in this browser so the phone's city chips lead with it next time. Reading and writing are guarded: storage can be blocked or full.
window.flowosVisitorCityGet = function () {
    try { return window.localStorage.getItem('flowos-visitor-city'); } catch { return null; }
};
window.flowosVisitorCitySet = function (city) {
    try { window.localStorage.setItem('flowos-visitor-city', city); } catch { /* storage blocked or full: the order stays as it was */ }
};
