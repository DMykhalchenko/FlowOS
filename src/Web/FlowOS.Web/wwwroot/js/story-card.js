// SPDX-License-Identifier: Apache-2.0
// #14115 (boards EventStory*, DeskEventStory) — the 9:16 picture of a class for a story. It is drawn here, in the browser: the same painter makes the preview and the 1080x1920 file, so what is
// saved is what was seen, and a photo of hers never leaves the phone. `layout`, `wrap`, `contrast` and `veilFor` are pure (StoryCardScriptTests runs this file); the rest is canvas and DOM.
const WIDTH = 1080;
const HEIGHT = 1920;

// The measures of the board in the pixels of the file (the board's picture is 380 px wide).
const EDGE = 86;
const TOP = 298;
const FOOT = 278;
const DRAG_TOP = 120;
const FOOT_GAP = 80;
const NAME = 53;
const HEADING = 153;
const TEXT = 58;
const WHEN = 72;

const DARK_VEIL = [26, 24, 20];
const LIGHT_VEIL = [249, 245, 238];

// Which family and weight the heading and the rest take. The display face is the serif of the product; its file has no ₴, so a price is always in the text face.
const FACES = {
    gentle: { heading: 'display', headingWeight: 600, headingSize: 1, weight: 400 },
    plain: { heading: 'sans', headingWeight: 500, headingSize: 0.72, weight: 400 },
    bold: { heading: 'sans', headingWeight: 800, headingSize: 0.72, weight: 600 },
};

function clamp(v, lo, hi) { return Math.max(lo, Math.min(Math.max(lo, hi), v)); }

export function wrap(text, font, max, measure) {
    const lines = [];
    let line = '';
    for (const word of String(text).split(/\s+/).filter(Boolean)) {
        const longer = line ? line + ' ' + word : word;
        if (measure(longer, font) <= max) {
            line = longer;
            continue;
        }
        if (line) lines.push(line);
        line = '';
        // A word wider than the picture is cut: an unbroken address must not run off the edge.
        for (const letter of word) {
            if (line && measure(line + letter, font) > max) {
                lines.push(line);
                line = '';
            }
            line += letter;
        }
    }
    if (line) lines.push(line);
    return lines;
}

function rows(picture) {
    const face = FACES[picture.font] || FACES.gentle;
    return [
        { text: [picture.name], size: NAME, weight: 600, family: 'sans', lead: 1.2, gap: 0 },
        { text: [picture.title], size: HEADING * face.headingSize, weight: face.headingWeight, family: face.heading, lead: 1.05, gap: 38 },
        { text: [picture.own], size: TEXT, weight: face.weight, family: 'sans', lead: 1.4, gap: 38 },
        { text: picture.when || [], size: WHEN, weight: 600, family: 'sans', lead: 1.4, gap: 86 },
        { text: [picture.place], size: TEXT, weight: face.weight, family: 'sans', lead: 1.4, gap: 38 },
        { text: [picture.price], size: TEXT, weight: face.weight, family: 'sans', lead: 1.4, gap: 38 },
    ].map(r => ({ ...r, text: r.text.filter(t => t && String(t).trim()) })).filter(r => r.text.length > 0);
}

function stack(items, scale, max, measure) {
    const lines = [];
    let y = 0;
    let width = 0;
    items.forEach((item, index) => {
        const font = { family: item.family, weight: item.weight, size: item.size * scale };
        if (index > 0) y += item.gap * scale;
        for (const part of item.text) {
            for (const text of wrap(part, font, max, measure)) {
                lines.push({ text, font, y, lead: item.lead * font.size });
                width = Math.max(width, measure(text, font));
                y += item.lead * font.size;
            }
        }
    });
    return { lines, width, height: y };
}

// Where every line stands, in the pixels of the file. Text that does not fit is made smaller as a whole, never cut and never laid over the foot.
export function layout(picture, measure) {
    const max = WIDTH - 2 * EDGE;
    const book = { text: picture.book, font: { family: 'sans', weight: 400, size: NAME } };
    const address = { text: picture.address, font: { family: 'sans', weight: 700, size: NAME } };
    const wide = measure(address.text, address.font);
    if (wide > max) address.font = { ...address.font, size: NAME * max / wide };
    const lead = NAME * 1.4;
    const footTop = HEIGHT - FOOT - 2 * lead;
    const foot = [book, address].map((line, i) => ({ ...line, x: EDGE, y: footTop + i * lead, lead }));

    const items = rows(picture);
    const room = footTop - FOOT_GAP - TOP;
    let scale = 1;
    let block = stack(items, scale, max, measure);
    while (block.height > room && scale > 0.3) {
        scale -= 0.04;
        block = stack(items, scale, max, measure);
    }

    const lowest = footTop - FOOT_GAP - block.height;
    let x = EDGE;
    let y = picture.position === 'top' ? TOP : picture.position === 'bottom' ? lowest : (TOP + lowest) / 2;
    if (Number.isFinite(picture.x) && Number.isFinite(picture.y)) {
        x = clamp(picture.x, EDGE, WIDTH - EDGE - block.width);
        y = clamp(picture.y, DRAG_TOP, lowest);
    }

    return {
        lines: [...block.lines.map(l => ({ ...l, x, y: y + l.y })), ...foot],
        block: { x, y, width: block.width, height: block.height },
        foot: { x: EDGE, y: footTop, width: max, height: 2 * lead },
    };
}

export function rgb(hex) {
    return [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16));
}

function luminance(colour) {
    const [r, g, b] = colour.map(v => {
        const c = v / 255;
        return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
    });
    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

export function contrast(a, b) {
    const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
    return (hi + 0.05) / (lo + 0.05);
}

// How much of a veil the background needs so that the ink keeps `target` : 1 against every colour that lies under the text; null when it already does.
export function veilFor(ink, colours, target) {
    const under = (colour, veil, alpha) => colour.map((v, i) => v + (veil[i] - v) * alpha);
    const worst = (veil, alpha) => Math.min(...colours.map(c => contrast(ink, under(c, veil, alpha))));
    if (worst(DARK_VEIL, 0) >= target) return null;
    const veil = contrast(ink, DARK_VEIL) >= contrast(ink, LIGHT_VEIL) ? DARK_VEIL : LIGHT_VEIL;
    for (let alpha = 0.04; alpha < 1; alpha += 0.04) {
        if (worst(veil, alpha) >= target) return { colour: veil, alpha };
    }
    return { colour: veil, alpha: 1 };
}

const states = new WeakMap();
let families = null;

function familyOf(name) {
    if (families === null) {
        const root = getComputedStyle(document.documentElement);
        families = {
            sans: root.getPropertyValue('--sans').trim() || 'sans-serif',
            display: root.getPropertyValue('--display').trim() || 'serif',
        };
    }
    return families[name];
}

const cssFont = font => `${font.weight} ${font.size}px ${familyOf(font.family)}`;

function measurer(ctx) {
    return (text, font) => {
        ctx.font = cssFont(font);
        return ctx.measureText(text).width;
    };
}

// A canvas does not wait for a web font: without this the first picture is drawn in the fallback face.
function fontsFor(picture) {
    if (!document.fonts) return Promise.resolve();
    const text = [picture.name, picture.title, picture.own, ...(picture.when || []), picture.place, picture.price, picture.book, picture.address].join(' ');
    const wanted = new Set(['400:sans', '600:sans', '700:sans']);
    for (const row of rows(picture)) wanted.add(`${row.weight}:${row.family}`);
    return Promise.all([...wanted].map(w => {
        const [weight, family] = w.split(':');
        return document.fonts.load(cssFont({ weight, family, size: 40 }), text).catch(() => []);
    }));
}

const photoOf = picture => (picture.photo && window.flowosCrop ? window.flowosCrop.kept(picture.photo) : null);

function paintBackground(ctx, picture) {
    const photo = photoOf(picture);
    if (photo) {
        ctx.drawImage(photo, 0, 0, WIDTH, HEIGHT);
        return;
    }
    // The line of a CSS `linear-gradient(160deg, …)`.
    const angle = 160 * Math.PI / 180;
    const half = (Math.abs(WIDTH * Math.sin(angle)) + Math.abs(HEIGHT * Math.cos(angle))) / 2;
    const dx = Math.sin(angle) * half;
    const dy = -Math.cos(angle) * half;
    const fill = ctx.createLinearGradient(WIDTH / 2 - dx, HEIGHT / 2 - dy, WIDTH / 2 + dx, HEIGHT / 2 + dy);
    for (const stop of picture.stops) fill.addColorStop(stop.at, stop.colour);
    ctx.fillStyle = fill;
    ctx.fillRect(0, 0, WIDTH, HEIGHT);
}

// The colours under the text, read from a tenth-size copy, so the veil is decided by this photo and this place, and is the same for the preview and the file.
function coloursUnder(picture, place) {
    const small = document.createElement('canvas');
    small.width = WIDTH / 10;
    small.height = HEIGHT / 10;
    const ctx = small.getContext('2d', { willReadFrequently: true });
    ctx.scale(0.1, 0.1);
    paintBackground(ctx, picture);
    const colours = [];
    for (const box of [place.block, place.foot]) {
        const x = Math.floor(box.x / 10);
        const y = Math.floor(box.y / 10);
        const w = Math.min(small.width - x, Math.ceil(box.width / 10));
        const h = Math.min(small.height - y, Math.ceil(box.height / 10));
        if (w < 1 || h < 1) continue;
        const data = ctx.getImageData(x, y, w, h).data;
        for (let i = 0; i < data.length; i += 4) colours.push([data[i], data[i + 1], data[i + 2]]);
    }
    return extremes(colours);
}

// Contrast depends on lightness alone, so the lightest and the darkest colour stand for all.
function extremes(colours) {
    const sorted = colours.map(c => [luminance(c), c]).sort((a, b) => a[0] - b[0]);
    return sorted.length === 0 ? [] : [sorted[0][1], sorted[sorted.length - 1][1]];
}

function paint(canvas, picture, framed) {
    const ctx = canvas.getContext('2d');
    ctx.setTransform(canvas.width / WIDTH, 0, 0, canvas.height / HEIGHT, 0, 0);
    paintBackground(ctx, picture);

    const place = layout(picture, measurer(ctx));
    const ink = rgb(picture.ink);
    const veil = veilFor(ink, coloursUnder(picture, place), photoOf(picture) ? 4.5 : 3);
    if (veil !== null) {
        ctx.fillStyle = `rgba(${veil.colour.join(',')},${veil.alpha})`;
        ctx.fillRect(0, 0, WIDTH, HEIGHT);
    }

    ctx.fillStyle = picture.ink;
    ctx.textBaseline = 'alphabetic';
    for (const line of place.lines) {
        ctx.font = cssFont(line.font);
        ctx.fillText(line.text, line.x, line.y + (line.lead - line.font.size) / 2 + line.font.size * 0.8);
    }

    if (framed) {
        ctx.strokeStyle = picture.ink;
        ctx.globalAlpha = 0.7;
        ctx.lineWidth = 6;
        ctx.setLineDash([18, 14]);
        ctx.beginPath();
        ctx.roundRect(EDGE - 38, place.block.y - 38, WIDTH - 2 * (EDGE - 38), place.block.height + 76, 46);
        ctx.stroke();
        ctx.setLineDash([]);
        ctx.globalAlpha = 1;
    }
    return place;
}

function repaint(state) {
    const shown = Math.round((state.canvas.clientWidth || 360) * (window.devicePixelRatio || 1));
    const width = Math.min(WIDTH, shown);
    if (state.canvas.width !== width) {
        state.canvas.width = width;
        state.canvas.height = Math.round(width * HEIGHT / WIDTH);
    }
    state.place = paint(state.canvas, state.picture, state.dotnet !== null);
    state.file = null;
    state.ready = null;
    clearTimeout(state.timer);
    // Made ahead of the press: a phone opens the share sheet only while the press is still being handled.
    if (state.dotnet !== null) state.timer = setTimeout(() => fileOf(state), 300);
}

function fileOf(state) {
    if (state.file === null) {
        const made = new Promise((resolve, reject) => {
            const canvas = document.createElement('canvas');
            canvas.width = WIDTH;
            canvas.height = HEIGHT;
            paint(canvas, state.picture, false);
            canvas.toBlob(blob => (blob ? resolve(new File([blob], 'flowos-story.jpg', { type: 'image/jpeg' })) : reject(new Error('the picture could not be encoded'))), 'image/jpeg', 0.95);
        });
        state.file = made;
        made.then(file => { if (state.file === made) state.ready = file; }).catch(() => { if (state.file === made) state.file = null; });
    }
    return state.file;
}

// A second press while the sheet is opening joins the first: the browser refuses a second share, and the refusal would be answered by saving the file.
function shareNow(state) {
    state.sharing ??= shareOnce(state).finally(() => { state.sharing = null; });
    return state.sharing;
}

async function shareOnce(state) {
    try {
        const file = state.ready || await fileOf(state);
        if (!navigator.canShare || !navigator.canShare({ files: [file] })) return 'unsupported';
        await navigator.share({ files: [file] });
        return 'shared';
    } catch (e) {
        return e && e.name === 'AbortError' ? 'cancelled' : 'failed';
    }
}

async function saveNow(state) {
    try {
        const file = state.ready || await fileOf(state);
        const url = URL.createObjectURL(file);
        const link = document.createElement('a');
        link.href = url;
        link.download = file.name;
        link.click();
        // Safari starts the save after the click returns, so the address must outlive it.
        setTimeout(() => URL.revokeObjectURL(url), 60_000);
        return 'saved';
    } catch {
        return 'failed';
    }
}

// The keys live in the dock, which the circuit answers a round trip later — too late for Safari to count it as a press. So the press itself starts the work here and the circuit collects the answer.
const ACTIONS = { 'story-share': shareNow, 'story-save': saveNow };

function onPress(state, event) {
    const key = event.target.closest ? event.target.closest('[data-dock-role]') : null;
    const role = key === null ? null : key.getAttribute('data-dock-role');
    if (role in ACTIONS) state.started[role] = ACTIONS[role](state);
}

function answer(canvas, role) {
    const state = states.get(canvas);
    if (!state) return 'failed';
    const started = state.started[role];
    delete state.started[role];
    return started || ACTIONS[role](state);
}

export function share(canvas) { return answer(canvas, 'story-share'); }

export function save(canvas) { return answer(canvas, 'story-save'); }

function makeDraggable(state) {
    const { canvas } = state;
    let from = null;
    canvas.addEventListener('pointerdown', e => {
        if (!state.place) return;
        from = { x: e.clientX, y: e.clientY, block: state.place.block, moved: false };
        canvas.setPointerCapture(e.pointerId);
    });
    canvas.addEventListener('pointermove', e => {
        if (from === null) return;
        const dx = e.clientX - from.x;
        const dy = e.clientY - from.y;
        if (!from.moved && Math.hypot(dx, dy) < 4) return;
        from.moved = true;
        const unit = WIDTH / canvas.clientWidth;
        state.picture = { ...state.picture, x: from.block.x + dx * unit, y: from.block.y + dy * unit };
        repaint(state);
    });
    const end = () => {
        const moved = from !== null && from.moved;
        from = null;
        if (moved) state.dotnet.invokeMethodAsync('TextMoved', state.place.block.x, state.place.block.y).catch(() => { });
    };
    canvas.addEventListener('pointerup', end);
    canvas.addEventListener('pointercancel', end);
}

// `dotnet` is given for the picture that is edited and sent; a small preview has none and is only drawn.
export async function show(canvas, picture, dotnet) {
    if (!canvas) return;
    let state = states.get(canvas);
    if (!state) {
        state = { canvas, dotnet: dotnet || null, place: null, file: null, ready: null, timer: 0, started: {}, turn: 0 };
        states.set(canvas, state);
        if (state.dotnet !== null) {
            makeDraggable(state);
            state.onPress = e => onPress(state, e);
            document.addEventListener('click', state.onPress, true);
        }
    }
    state.picture = picture;
    const turn = ++state.turn;
    await fontsFor(picture);
    if (turn === state.turn && canvas.isConnected) repaint(state);
}

export function release(canvas) {
    const state = canvas ? states.get(canvas) : null;
    if (!state) return;
    clearTimeout(state.timer);
    state.turn++;
    if (state.onPress) document.removeEventListener('click', state.onPress, true);
    states.delete(canvas);
}
