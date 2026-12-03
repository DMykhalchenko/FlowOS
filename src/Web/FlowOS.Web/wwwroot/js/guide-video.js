// SPDX-License-Identifier: Apache-2.0
// The how-to clip of a guide (#12020, board GuideVideoStates). The <video> is rendered muted, looping, playsinline, preload="none"
// with its poster, so nothing of the file is fetched before this module says play:
//
//   on screen    → play (at least half of the frame visible); off screen → pause. play() is what starts the download.
//   less motion  → (prefers-reduced-motion: reduce) the poster stays and a play key is shown; the clip plays only after
//                  a tap on it, and from then on it pauses off screen and resumes on screen like any other.
//   analytics    → video_start the first time the clip plays, video_complete the first time it reaches its end (a
//                  looping video never fires `ended`, so the end is the moment its time jumps back), once each per page,
//                  with the guide's slug and the clip. flowosAnalytics only pushes to dataLayer; GA4 sees it after consent.
const bound = new WeakMap();

// What the clip should do now. `started` is false only while a less-motion visitor has not pressed play.
export function action(visible, reduced, started) {
    if (reduced && !started) return 'wait';
    return visible ? 'play' : 'pause';
}

// True when this timeupdate is the clip's end: its time went back (the loop restarted) or it is within
// a quarter second of its duration.
export function reachedEnd(previous, current, duration) {
    if (!(duration > 0)) return false;
    return current + 0.5 < previous || current >= duration - 0.25;
}

function track(name, params) {
    if (window.flowosAnalytics && typeof window.flowosAnalytics.track === 'function') window.flowosAnalytics.track(name, params);
}

export function attach(figure, guide, clip) {
    if (!figure || bound.has(figure)) return;
    const video = figure.querySelector('video');
    const key = figure.querySelector('[data-guide-video-play]');
    if (!video) return;
    // Blazor's interactive render writes `muted` as an attribute, which sets only defaultMuted: the property stays false
    // (measured in Chrome, #12020), and the autoplay policy then refuses play() without a gesture. The property is what counts.
    video.muted = true;

    const reduced = !!(window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches);
    const state = { visible: false, started: !reduced, sentStart: false, sentEnd: false, last: 0 };
    const params = { guide: guide, clip: clip };

    const apply = () => {
        const next = action(state.visible, reduced, state.started);
        if (next === 'play' && video.paused) {
            const p = video.play();
            if (p && typeof p.catch === 'function') p.catch(() => { });
        } else if (next === 'pause' && !video.paused) {
            video.pause();
        }
    };

    const onPlaying = () => {
        if (state.sentStart) return;
        state.sentStart = true;
        track('video_start', params);
    };
    const onTime = () => {
        const now = video.currentTime;
        if (!state.sentEnd && state.sentStart && reachedEnd(state.last, now, video.duration)) {
            state.sentEnd = true;
            track('video_complete', params);
        }
        state.last = now;
    };
    const onKey = () => {
        state.started = true;
        if (key) key.hidden = true;
        apply();
    };

    video.addEventListener('playing', onPlaying);
    video.addEventListener('timeupdate', onTime);
    if (key) {
        key.hidden = !reduced;
        key.addEventListener('click', onKey);
    }

    let observer = null;
    if (typeof IntersectionObserver === 'function') {
        observer = new IntersectionObserver(entries => {
            for (const entry of entries) state.visible = entry.isIntersecting && entry.intersectionRatio >= 0.5;
            apply();
        }, { threshold: [0, 0.5] });
        observer.observe(figure);
    }

    bound.set(figure, () => {
        if (observer) observer.disconnect();
        video.removeEventListener('playing', onPlaying);
        video.removeEventListener('timeupdate', onTime);
        if (key) key.removeEventListener('click', onKey);
        video.pause();
    });
}

export function detach(figure) {
    const release = figure && bound.get(figure);
    if (!release) return;
    bound.delete(figure);
    release();
}
