// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Drafts;

// #7505 / DEC-285 items 4-5 — typed input that survives a lost circuit. The draft lives in the tab's sessionStorage (draft-store.js), keyed by
// actor + screen + object, so one account's draft is never put back for another in the same tab. A component restores it in its own
// OnInitialized (JS never sets the DOM of a bound field) and clears it on sending. The wizard is not a client: it has its server draft (#7306).
public interface IDraftStore
{
    // The value to put on the field's data-draft-key, so draft-store.js writes every keystroke without a round trip through the circuit.
    string FieldKey(Guid actorId, string screen, string obj);

    ValueTask<string?> LoadAsync(Guid actorId, string screen, string obj);

    // false = nothing was kept (an excluded field, no storage, no browser yet) — the caller must not count on the draft.
    ValueTask<bool> SaveAsync(Guid actorId, string screen, string obj, string value, DraftFieldAttributes field);

    ValueTask ClearAsync(Guid actorId, string screen, string obj);
}

// What the field says about itself; type=password, autocomplete=one-time-code and payment fields are never stored.
public readonly record struct DraftFieldAttributes(string? Type = null, string? Autocomplete = null, string? Name = null);
