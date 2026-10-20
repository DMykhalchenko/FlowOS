// SPDX-License-Identifier: Apache-2.0
// D45-V3 (#7649) — the fields of a form in the order they stand on the PAGE.
//
// FormFieldRegistry keeps fields in the order they were DRAWN, and a field that is drawn again (a block swapped when a type is chosen, a section
// that opens) registers after its neighbours although it sits between them. Which field is «first» is the browser's to say, so the summary asks:
// it hands over the input ids and gets them back in document order. An id that is not in the document yet keeps its place at the end.
export function orderByDocument(ids) {
    const found = [];
    const missing = [];

    for (const id of ids) {
        const element = document.getElementById(id);
        (element ? found : missing).push({ id, element });
    }

    found.sort((a, b) => {
        if (a.element === b.element)
            return 0;

        return a.element.compareDocumentPosition(b.element) & Node.DOCUMENT_POSITION_FOLLOWING ? -1 : 1;
    });

    return found.concat(missing).map(entry => entry.id);
}
