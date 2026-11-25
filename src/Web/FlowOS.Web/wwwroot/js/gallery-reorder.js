// SPDX-License-Identifier: Apache-2.0
// #9377, boards GalleryEditDrag / DeskGalleryEdit — drag-to-reorder for the gallery tile grid.
// A mouse drags by the handle; a finger (or pen) drags by holding the tile. The tile follows the pointer; on release the index under
// the pointer is the new place and .NET is told (Move(from, to)). The tiles are the only thing it knows: it keeps no order of its own.
(function () {
    'use strict';

    var HOLD_MS = 350;
    var MOVE_SLOP = 8;
    var instances = new WeakMap();

    function tiles(root) {
        return Array.prototype.slice.call(root.querySelectorAll('[data-gre-tile]'));
    }

    function attach(root, dotNet) {
        if (instances.has(root)) return;
        var st = { timer: 0, drag: null, pending: null };
        instances.set(root, st);

        function reset() {
            clearTimeout(st.timer);
            if (st.drag) {
                st.drag.tile.classList.remove('gre-dragging');
                st.drag.tile.style.transform = '';
                st.drag.tile.style.zIndex = '';
                root.classList.remove('gre-active');
            }
            st.drag = null;
            st.pending = null;
        }

        function begin(e) {
            var p = st.pending;
            if (!p) return;
            st.drag = { tile: p.tile, index: p.index, startX: p.x, startY: p.y, id: e.pointerId };
            st.pending = null;
            p.tile.classList.add('gre-dragging');
            p.tile.style.zIndex = '5';
            root.classList.add('gre-active');
            try { p.tile.setPointerCapture(e.pointerId); } catch { /* the pointer may already be gone */ }
        }

        root.addEventListener('pointerdown', function (e) {
            if (e.button !== undefined && e.button !== 0) return;
            var tile = e.target.closest('[data-gre-tile]');
            if (!tile || !root.contains(tile)) return;
            if (e.target.closest('[data-gre-remove]')) return;
            var all = tiles(root);
            var index = all.indexOf(tile);
            var mouse = e.pointerType === 'mouse';
            if (mouse && !e.target.closest('[data-gre-handle]')) return;
            st.pending = { tile: tile, index: index, x: e.clientX, y: e.clientY };
            if (mouse) begin(e);
            else st.timer = setTimeout(function () { begin(e); }, HOLD_MS);
        });

        root.addEventListener('pointermove', function (e) {
            if (st.pending && !st.drag) {
                var dx = e.clientX - st.pending.x, dy = e.clientY - st.pending.y;
                if (Math.abs(dx) > MOVE_SLOP || Math.abs(dy) > MOVE_SLOP) { clearTimeout(st.timer); st.pending = null; }
                return;
            }
            if (!st.drag) return;
            e.preventDefault();
            st.drag.tile.style.transform =
                'translate(' + (e.clientX - st.drag.startX) + 'px,' + (e.clientY - st.drag.startY) + 'px) rotate(3deg)';
        }, { passive: false });

        function finish(e, cancelled) {
            clearTimeout(st.timer);
            var d = st.drag;
            if (!d) { st.pending = null; return; }
            var from = d.index, to = from;
            if (!cancelled) {
                d.tile.style.pointerEvents = 'none';
                var under = document.elementFromPoint(e.clientX, e.clientY);
                d.tile.style.pointerEvents = '';
                var target = under && under.closest('[data-gre-tile]');
                if (target && root.contains(target)) to = tiles(root).indexOf(target);
            }
            reset();
            // A held tile that is dropped is a MOVE, not a tap on the tile's edit key (D52-X34): the click the release can still produce is swallowed.
            st.noClickUntil = Date.now() + 400;
            if (to !== from && to >= 0) dotNet.invokeMethodAsync('Move', from, to);
        }

        root.addEventListener('click', function (e) {
            if (st.noClickUntil && Date.now() < st.noClickUntil && e.target.closest('[data-gre-edit]')) {
                e.stopPropagation();
                e.preventDefault();
            }
        }, true);

        root.addEventListener('pointerup', function (e) { finish(e, false); });
        root.addEventListener('pointercancel', function (e) { finish(e, true); });
        // A long press on a phone opens the image menu and starts a scroll; neither belongs to a held tile.
        root.addEventListener('contextmenu', function (e) { if (e.target.closest('[data-gre-tile]')) e.preventDefault(); });
        root.addEventListener('touchmove', function (e) { if (st.drag) e.preventDefault(); }, { passive: false });
    }

    function detach(root) {
        instances.delete(root);
    }

    window.flowosGalleryReorder = { attach: attach, detach: detach };
})();
