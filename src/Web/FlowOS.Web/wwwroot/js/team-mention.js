// SPDX-License-Identifier: Apache-2.0
// «@» in the field of the team chat (board ChatTeamMention, #9400 part 4b). Blazor cannot suppress a key conditionally, and while the member list is open the Enter / arrow / Escape keys belong to the list,
// not to the textarea: this module holds that one decision. The list itself, its filter and the pick are .NET; here only the keys, the caret and the focus.
const bound = new WeakMap();
const KEYS = new Set(['Enter', 'ArrowUp', 'ArrowDown', 'Escape', 'Tab']);

export function attach(field, dotnet) {
    if (bound.has(field)) return;
    const onKey = (e) => {
        if (field.dataset.mentionOpen !== '1' || !KEYS.has(e.key) || e.isComposing) return;
        // A modified Enter (Ctrl/Meta+Enter sends) is not the list's.
        if (e.key === 'Enter' && (e.ctrlKey || e.metaKey || e.shiftKey)) return;
        e.preventDefault();
        dotnet.invokeMethodAsync('OnMentionKey', e.key);
    };
    field.addEventListener('keydown', onKey);
    bound.set(field, onKey);
}

export function detach(field) {
    const onKey = bound.get(field);
    if (onKey) field.removeEventListener('keydown', onKey);
    bound.delete(field);
}

// Whether the list is open: the keys above are taken only while it is.
export function setOpen(field, open) {
    if (open) field.dataset.mentionOpen = '1';
    else delete field.dataset.mentionOpen;
}

export function caret(field) {
    return field.selectionStart ?? field.value.length;
}

export function focusAt(field, position) {
    field.focus({ preventScroll: true });
    field.setSelectionRange(position, position);
}
