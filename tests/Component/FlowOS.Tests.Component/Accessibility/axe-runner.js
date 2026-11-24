// SPDX-License-Identifier: Apache-2.0
// #7522 (D31-P1, DEC-289) — runs axe-core over one HTML document read from stdin and prints the result as JSON on stdout. Called by AxeAudit.cs; nothing here touches the network: jsdom loads no
// resource (no `resources` option), axe-core is the pinned copy in node_modules, and the page is the string the test rendered.
// WCAG 2 A and AA only (tags wcag2a, wcag2aa). `color-contrast` is off on purpose: jsdom has no layout and no cascade from the app's stylesheets, so the rule can only answer «incomplete» here;
// the contrast of the tokens is held by InkContrastGuardTests and IdentityAvatarContrastGuardTests.
'use strict';

const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const axeSource = fs.readFileSync(require.resolve('axe-core/axe.min.js'), 'utf8');
const html = fs.readFileSync(0, 'utf8');

const dom = new JSDOM(html, { runScripts: 'outside-only', pretendToBeVisual: true });
dom.window.eval(axeSource);

dom.window.axe
    .run(dom.window.document, {
        runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa'] },
        rules: { 'color-contrast': { enabled: false } },
    })
    .then(result => {
        const violations = result.violations.map(v => ({
            id: v.id,
            impact: v.impact,
            help: v.help,
            nodes: v.nodes.map(n => ({ target: n.target.join(' '), html: n.html })),
        }));
        process.stdout.write(JSON.stringify({ axe: dom.window.axe.version, rulesRun: result.passes.length + result.violations.length, violations }));
    })
    .catch(error => {
        process.stderr.write(String(error && error.stack ? error.stack : error));
        process.exit(2);
    });
