#!/usr/bin/env python3
# SPDX-License-Identifier: Apache-2.0
"""Regenerates every app icon of FlowOS.Web and of the Android app (src/App) from ONE source: the trisceleon path in scripts/tooling/app-icons/flow-mark.path
(the board symbol `flowMark`, viewBox 512). Needs ImageMagick (`magick`/`convert`). #7544, DEC-299 item 3.

    python3 scripts/tooling/app-icons.py            # writes the files under src/Web/FlowOS.Web/wwwroot and src/App/FlowOS.App
    python3 scripts/tooling/app-icons.py --check    # exit 1 when the files on disk differ from what the source makes

The path is eight subpaths: 0 and 1 are the thin outer ring, 2 3 6 the three blades, 4 5 7 the three holes (even-odd). The 16 px favicon draws no ring —
at 16 px the ring's line merges with the holes (D33 / DEC-299) — and the monochrome icon draws none either, so a tint reads as the blades.
"""

import os
import re
import subprocess
import sys
import tempfile

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
WWW = os.path.join(ROOT, "src", "Web", "FlowOS.Web", "wwwroot")
APP = os.path.join(ROOT, "src", "App", "FlowOS.App")
SRC = os.path.join(os.path.dirname(__file__), "app-icons", "flow-mark.path")

MARK = "#4f6a33"  # 4.53:1 on PAPER (DEC-299); the take-ink of the light theme
PAPER = "#e8ddc8"
DARK_BG = "#1f1e19"
DARK_MARK = "#9fbb7c"

D = open(SRC, encoding="utf-8").read().strip()
PARTS = re.split(r"(?<=Z) (?=M)", D)
assert len(PARTS) == 8, len(PARTS)
RING = " ".join(PARTS[:2])
BLADES = " ".join(PARTS[2:])
WHOLE = D
RING_CENTRE = 258.0  # the ring's bounding box is 129..387
RING_SPAN = 258.0
BLADES_SPAN = 218.0  # the blades' bounding box is 146..364 (x), 148..364 (y)
BLADES_CENTRE = (255.0, 256.0)


def svg(size, body):
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="{size}" height="{size}" viewBox="0 0 {size} {size}">{body}</svg>'


def mark(path, span, centre, size, fraction, colour):
    scale = size * fraction / span
    cx, cy = centre if isinstance(centre, tuple) else (centre, centre)
    tx, ty = size / 2 - cx * scale, size / 2 - cy * scale
    return f'<path transform="translate({tx:.3f} {ty:.3f}) scale({scale:.5f})" d="{path}" fill="{colour}" fill-rule="evenodd"/>'


def render(markup, out, size, work=None):
    """Draws at 8x and reduces, so a small icon is anti-aliased rather than hinted."""
    big = size * 8
    scaled = re.sub(
        r'(width|height)="%d"' % size,
        lambda m: f'{m.group(1)}="{big}"',
        markup,
        count=2,
    )
    with tempfile.NamedTemporaryFile(
        "w", suffix=".svg", delete=False, encoding="utf-8"
    ) as f:
        f.write(scaled)
        tmp = f.name
    try:
        subprocess.run(
            [
                "magick",
                "-background",
                "none",
                "-density",
                "96",
                tmp,
                "-filter",
                "Lanczos",
                "-resize",
                f"{size}x{size}",
                f"PNG32:{out}",
            ],
            check=True,
        )
    finally:
        os.unlink(tmp)


def rounded(size, radius, colour):
    return f'<rect width="{size}" height="{size}" rx="{radius:.2f}" fill="{colour}"/>'


def build(outdir):
    files = {}

    def make(rel, size, markup):
        path = os.path.join(outdir, rel)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        render(markup, path, size)
        files[rel] = path

    for size in (192, 512):
        # any: a rounded square (20 % radius), the whole mark with its ring at 73 % of the side
        make(
            f"icons/icon-{size}.png",
            size,
            svg(
                size,
                rounded(size, size * 0.2, PAPER)
                + mark(WHOLE, RING_SPAN, RING_CENTRE, size, 0.734, MARK),
            ),
        )
        # maskable: full bleed; the ring inside the 80 % safe zone (69 % of the side)
        make(
            f"icons/icon-maskable-{size}.png",
            size,
            svg(
                size,
                f'<rect width="{size}" height="{size}" fill="{PAPER}"/>'
                + mark(WHOLE, RING_SPAN, RING_CENTRE, size, 0.6875, MARK),
            ),
        )

    # monochrome: one colour on transparency (the system tints it); the blades and holes only, inside the 66 % safe circle
    make(
        "icons/icon-monochrome-512.png",
        512,
        svg(512, mark(BLADES, BLADES_SPAN, BLADES_CENTRE, 512, 0.62, "#000000")),
    )

    make(
        "apple-touch-icon.png",
        180,
        svg(
            180,
            f'<rect width="180" height="180" fill="{PAPER}"/>'
            + mark(WHOLE, RING_SPAN, RING_CENTRE, 180, 0.6875, MARK),
        ),
    )

    for tag, bg, fg in (("", PAPER, MARK), ("-dark", DARK_BG, DARK_MARK)):
        make(
            f"favicon{tag}-32.png",
            32,
            svg(
                32,
                rounded(32, 3.2, bg)
                + mark(WHOLE, RING_SPAN, RING_CENTRE, 32, 0.82, fg),
            ),
        )
        # 16 px: no outer ring (its line merges with the holes at this size) — the blades fill the square instead
        make(
            f"favicon{tag}-16.png",
            16,
            svg(
                16,
                rounded(16, 2.4, bg)
                + mark(BLADES, BLADES_SPAN, BLADES_CENTRE, 16, 0.80, fg),
            ),
        )

    make(
        ".favicon-48.png",
        48,
        svg(
            48,
            rounded(48, 4.8, PAPER)
            + mark(WHOLE, RING_SPAN, RING_CENTRE, 48, 0.82, MARK),
        ),
    )
    ico = os.path.join(outdir, "favicon.ico")
    subprocess.run(
        [
            "magick",
            files["favicon-16.png"],
            files["favicon-32.png"],
            files[".favicon-48.png"],
            ico,
        ],
        check=True,
    )
    files["favicon.ico"] = ico
    os.unlink(files.pop(".favicon-48.png"))
    return files


def app_svg(body):
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="432" height="432" viewBox="0 0 432 432">{body}</svg>\n'


def app_vector(path, span, centre, fraction, colour):
    """An Android vector drawable of 108 dp, the canvas of an adaptive icon."""
    scale = 108 * fraction / span
    cx, cy = centre if isinstance(centre, tuple) else (centre, centre)
    tx, ty = 54 - cx * scale, 54 - cy * scale
    return f"""<?xml version="1.0" encoding="utf-8"?>
<!-- Made by scripts/tooling/app-icons.py: change the script, not this file. -->
<vector xmlns:android="http://schemas.android.com/apk/res/android" android:width="108dp" android:height="108dp" android:viewportWidth="108" android:viewportHeight="108">
    <group android:scaleX="{scale:.5f}" android:scaleY="{scale:.5f}" android:translateX="{tx:.3f}" android:translateY="{ty:.3f}">
        <path android:fillColor="{colour}" android:fillType="evenOdd" android:pathData="{path}" />
    </group>
</vector>
"""


def app_files():
    """The Android app's sources, as text: MAUI draws the PNG sizes from the SVGs, the system draws the vectors."""
    # Of the 108 dp canvas a launcher shows the middle 72 dp and may cut that to a circle: at 48 % the ring takes 72 % of what is seen, as in the maskable icon.
    mark_svg = app_svg(mark(WHOLE, RING_SPAN, RING_CENTRE, 432, 0.48, MARK))
    ground = app_svg(f'<rect width="432" height="432" fill="{PAPER}"/>')
    drawable = "Platforms/Android/Resources/"
    return {
        "Resources/AppIcon/appicon.svg": ground,
        "Resources/AppIcon/appiconfg.svg": mark_svg,
        "Resources/Splash/splash.svg": mark_svg,
        # themed icons (Android 13): the blades alone, as in the web manifest, so a tint reads as one shape
        drawable + "drawable/flow_icon_monochrome.xml": app_vector(
            BLADES, BLADES_SPAN, BLADES_CENTRE, 0.44, "#ff000000"
        ),
        drawable + "drawable/flow_splash_dark.xml": app_vector(
            WHOLE, RING_SPAN, RING_CENTRE, 0.48, DARK_MARK
        ),
    }


def write_app():
    for rel, text in app_files().items():
        path = os.path.join(APP, rel)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)


def stale_app():
    stale = []
    for rel, text in app_files().items():
        path = os.path.join(APP, rel)
        if not os.path.exists(path) or open(path, encoding="utf-8").read() != text:
            stale.append(rel)
    return stale


def main():
    if "--check" in sys.argv:
        with tempfile.TemporaryDirectory() as tmp:
            made = build(tmp)
            stale = stale_app()
            for rel, path in made.items():
                target = os.path.join(WWW, rel)
                # compare pixels, not bytes: PNG encoders differ between machines
                frames = [""] if not rel.endswith(".ico") else ["[0]", "[1]", "[2]"]
                r = None
                for frame in frames:
                    r = subprocess.run(
                        [
                            "magick",
                            "compare",
                            "-metric",
                            "AE",
                            "-fuzz",
                            "2%",
                            path + frame,
                            target + frame,
                            "null:",
                        ],
                        capture_output=True,
                        text=True,
                    )
                    if r.returncode > 1 or float((r.stderr or "0").split()[0]) > 0:
                        break
                if (
                    not os.path.exists(target)
                    or r.returncode > 1
                    or float((r.stderr or "0").split()[0]) > 0
                ):
                    stale.append(rel)
            print(
                "stale: " + ", ".join(stale) if stale else "app icons match the source"
            )
            sys.exit(1 if stale else 0)
    build(WWW)
    write_app()
    print("wrote the app icons under", WWW, "and", APP)


if __name__ == "__main__":
    main()
