// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Seeding;

// flowos-ops#2902 — what the stand-state door says about a state. `Spaces` and `Accounts` are what a capture run needs to walk the state: the slugs of its spaces and the
// e-mail addresses of its accounts, as the catalogue declares them. They are the NAMES of the state's current generation — a reset archives the old ones under tombstone names and seeds
// these again — so they do not change with it. No password is listed: a signed-in session is minted by the stand-session door for the e-mail (`scripts/tooling/stand-session.ps1`), for
// whoever already holds the stand secret. `Stands` (layer 6, D10) are the stands whose boot seeds all of the state's data — the daily reset of the demo stand takes the states that list «demo».
internal sealed record StandStateListing(
    string Name,
    string Role,
    string Summary,
    bool HasData,
    bool Resettable,
    int? PendingLayer,
    IReadOnlyList<string> Scenarios,
    IReadOnlyList<string> Spaces,
    IReadOnlyList<string> Accounts,
    IReadOnlyList<string> Stands)
{
    public static StandStateListing Of(StandState state) => new(
        state.Name,
        state.Role.ToString().ToLowerInvariant(),
        state.Summary,
        state.HasData,
        StandScope.IsResettable(state),
        state.PendingLayer,
        state.Scenarios,
        state.Spaces,
        state.Accounts,
        StandCatalog.StandsCarrying(state));
}
