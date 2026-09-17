// SPDX-License-Identifier: Apache-2.0
// #5727 — an admin money field (currently just the checkout amount) reads as money while the operator
// is typing, not only after they leave it. Same shape as phone-format.js: delegated on document so it
// survives Blazor InteractiveServer re-renders, rewrites the box per KEYSTROKE client-side with no
// Blazor round-trip (FlowLineField still binds/commits on change — see its class-level comment), and
// targets fields by a data attribute rather than input type, since a money field is `type="text"`
// (a native `type="number"` box refuses the grouping space and ₴ mark outright).
(function () {
    'use strict';

    var SUFFIX = ' ₴'; // NBSP + ₴ — NBSP so the mark never wraps onto its own line
    var GROUP_SEP = ' ';

    function isMoneyField(el) {
        return el instanceof HTMLInputElement && el.hasAttribute('data-money-input');
    }

    function digitsOf(value) {
        return value.replace(/\D/g, '');
    }

    // Only the FIRST comma/dot the person types is the decimal separator; a later one is just another
    // keystroke digitsOf() will discard along with everything else non-numeric.
    function findSeparatorIndex(raw) {
        for (var i = 0; i < raw.length; i++) {
            if (raw[i] === ',' || raw[i] === '.') return i;
        }
        return -1;
    }

    function splitAmount(raw) {
        var sepIndex = findSeparatorIndex(raw);

        if (sepIndex === -1)
            return { integer: digitsOf(raw), fraction: null };

        return {
            integer: digitsOf(raw.slice(0, sepIndex)),
            // Money.FromUah rounds to the kopeck, so the box never offers more precision than what
            // actually gets submitted.
            fraction: digitsOf(raw.slice(sepIndex + 1)).slice(0, 2)
        };
    }

    function groupInteger(digits) {
        digits = digits.replace(/^0+(?=\d)/, '');
        var grouped = '';
        for (var i = 0; i < digits.length; i++) {
            if (i > 0 && (digits.length - i) % 3 === 0)
                grouped += GROUP_SEP;
            grouped += digits[i];
        }
        return grouped;
    }

    // Leaves a half-typed fraction alone rather than inventing a trailing 0 — padding to exactly two
    // decimals happens server-side, on commit, alongside the round-trip through Money.FromUah that
    // already normalizes the field to its canonical display (CheckoutPage.OnAmountChanged): doing it
    // here too would race that reformat, and only one of the two ever needs to run first.
    function formatAmount(raw) {
        var parts = splitAmount(raw);
        var hasFraction = parts.fraction !== null;
        if (parts.integer === '' && !hasFraction)
            return '';

        var integer = groupInteger(parts.integer === '' ? '0' : parts.integer);

        return integer + (hasFraction ? ',' + parts.fraction : '') + SUFFIX;
    }

    // Caret placed after the Nth digit of the formatted string — counted in digits, like
    // phone-format.js's caretAfterDigit, so grouping separators and the suffix never drag it.
    function caretAfterDigit(value, digitIndex) {
        if (digitIndex <= 0)
            return 0;

        var seen = 0;
        for (var i = 0; i < value.length; i++) {
            if (value[i] >= '0' && value[i] <= '9') {
                seen++;
                if (seen === digitIndex)
                    return i + 1;
            }
        }

        return value.length;
    }

    document.addEventListener('input', function (e) {
        var input = e.target;
        if (!isMoneyField(input))
            return;

        var raw = input.value;
        var formatted = formatAmount(raw);
        if (formatted === raw)
            return;

        var caret = input.selectionStart === null ? raw.length : input.selectionStart;
        var digitsBefore = digitsOf(raw.slice(0, caret)).length;
        var sepIndex = findSeparatorIndex(raw);
        var afterSeparator = sepIndex !== -1 && caret > sepIndex;

        input.value = formatted;

        var next = caretAfterDigit(formatted, digitsBefore);
        // The typed separator (',' or '.') isn't a digit, so caretAfterDigit stops right before it —
        // reformatting a '.' into ',' would otherwise leave the caret ahead of the new comma, and the
        // next digit typed lands back in the integer part instead of the fraction (#5790).
        if (afterSeparator && formatted[next] === ',')
            next += 1;
        input.setSelectionRange(next, next);
    });
})();
