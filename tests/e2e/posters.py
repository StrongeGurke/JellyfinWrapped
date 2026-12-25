#!/usr/bin/env python3
"""Draws posters for the invented library, so that screenshots look like a real server.

    python3 tests/e2e/posters.py OUT_FOLDER
"""
import math
import os
import random
import sys

from playwright.sync_api import sync_playwright

import world

W, H = 400, 600


def circle(x, y, r, fill, more=""):
    return '<circle cx="%s" cy="%s" r="%s" fill="%s" %s/>' % (x, y, r, fill, more)


def path(d, fill, more=""):
    return '<path d="%s" fill="%s" %s/>' % (d, fill, more)


def ridge(dice, y, rough, fill, opacity=1.0):
    points = ["M0 600"] + ["L%d %d" % (x, y + dice.randint(-rough, rough)) for x in range(0, W + 41, 40)] + ["L440 600Z"]
    return path(" ".join(points), fill, 'opacity="%s"' % opacity)


def waves(y, step, count, fill):
    return "".join(path("M-20 %d q35 -26 70 0 t70 0 t70 0 t70 0 t70 0 t70 0 V600 H-20Z" % (y + n * step), fill, 'opacity="%s" transform="translate(%d 0)"' % (0.25 + n * 0.12, n * -17)) for n in range(count))


def stars(dice, count, fill, low=420):
    return "".join(circle(dice.randint(0, W), dice.randint(0, low), dice.choice([0.8, 1.2, 2]), fill) for _ in range(count))


def scene(title, dark, light):
    dice = random.Random(title)
    lamp = lambda x, y, s: circle(x, y, 34 * s, light, 'opacity=".25"') + path("M%s %s l%s %s l%s 0 l%s %sZ" % (x - 11 * s, y - 14 * s, -5 * s, 30 * s, 32 * s, -5 * s, -30 * s), light)
    art = {
        "Lanternfall": lambda: stars(dice, 50, "#fff") + "".join(lamp(dice.randint(20, 380), dice.randint(60, 400), dice.uniform(0.5, 1.5)) for _ in range(13)) + ridge(dice, 500, 24, "#120a2c"),
        "Station Below": lambda: "".join('<rect x="%d" y="%d" width="%d" height="%d" rx="%d" fill="none" stroke="%s" stroke-width="3" opacity="%s"/>' % (200 - n * 24, 270 - n * 32, n * 48, n * 64, n * 24, light, 1 - n * 0.1) for n in range(1, 10)) + circle(200, 270, 12, light),
        "Small Hours Diner": lambda: '<rect x="60" y="300" width="280" height="130" fill="#3d0718"/><rect x="80" y="325" width="240" height="60" fill="%s"/><rect x="40" y="285" width="320" height="18" fill="%s"/>' % (light, "#ef476f") + circle(290, 130, 46, light) + circle(272, 118, 42, "#6b1030") + "".join('<rect x="%d" y="348" width="12" height="38" rx="6" fill="#3d0718"/>' % x for x in (110, 170, 200, 280)),
        "The Tidewrights": lambda: circle(200, 210, 88, light) + waves(260, 42, 7, "#04506f") + path("M150 262 h100 l-20 32 h-62Z M198 258 v-110 l56 100Z", "#021b2b"),
        "Copperline": lambda: circle(200, 240, 120, light) + ridge(dice, 330, 14, "#4a2511") + "".join('<rect x="%d" y="%d" width="9" height="400" fill="#160a03"/><rect x="%d" y="%d" width="70" height="7" fill="#160a03"/>' % (x, y, x - 30, y + 18) for x, y in ((60, 130), (190, 200), (290, 250), (355, 285))) + path("M65 150 Q130 260 195 220 T360 302", "none", 'stroke="#160a03" stroke-width="3"'),
        "Glasshouse Nine": lambda: "".join(path("M200 %d L%d %d L200 %d L%d %dZ" % (100 + n * 40, 340 - n * 16, 210 + n * 30, 440 - n * 14, 60 + n * 16, 210 + n * 30), light, 'opacity="%s"' % (0.12 + n * 0.07)) for n in range(6)) + path("M200 440 V260 M200 340 q50 -10 60 -60 q-50 0 -60 60 M200 370 q-50 -10 -60 -60 q50 0 60 60", "none", 'stroke="#08170f" stroke-width="7"'),
        "Paper Moons Inc.": lambda: "".join('<path d="M%d 0 V%d" stroke="#fff" opacity=".5"/>' % (x, y - r) + circle(x, y, r, c) for x, y, r, c in ((80, 170, 44, light), (205, 290, 70, "#ffe29a"), (325, 150, 36, "#ff8fab"), (320, 360, 40, "#c8b6ff"), (85, 380, 34, "#fff"))),
        "The Night Ferry Club": lambda: stars(dice, 70, "#dfe6ff", 260) + path("M60 330 h280 l-34 60 H96Z", "#05070f") + '<rect x="110" y="285" width="170" height="45" fill="#1b2242"/>' + "".join(circle(130 + n * 26, 307, 7, "#ffe08a") for n in range(6)) + waves(380, 36, 6, "#3a4a9f"),
        "Orbit of Dust": lambda: stars(dice, 60, "#fff") + circle(200, 260, 96, light) + circle(168, 230, 96, "#2c0f3f", 'opacity=".55" clip-path="circle(96px at 200px 260px)"') + '<ellipse cx="200" cy="260" rx="185" ry="34" fill="none" stroke="#ffd9a0" stroke-width="7" transform="rotate(-18 200 260)"/>' + path("M115 290 A96 96 0 0 0 285 215 Q220 270 115 290Z", light),
        "Last Train to Vesper": lambda: circle(200, 180, 76, light) + path("M200 260 L40 600 H360Z", "#1b0b0b") + "".join('<rect x="%d" y="%d" width="%d" height="%d" fill="%s"/>' % (200 - (y - 240) * 0.45, y, (y - 240) * 0.9, max(3, (y - 250) / 26), light) for y in range(275, 600, 36)) + ridge(dice, 270, 8, "#5e2c25", 0.6),
        "The Clockmakers Fox": lambda: circle(200, 250, 150, "#f7f0d8") + "".join('<rect x="197" y="112" width="6" height="18" fill="#173d2b" transform="rotate(%d 200 250)"/>' % (n * 30) for n in range(12)) + path("M125 190 L160 235 H240 L275 190 L268 290 L200 355 L132 290Z", light) + path("M160 300 L200 355 L240 300 L200 320Z", "#fff") + circle(172, 270, 7, "#1b1b1b") + circle(228, 270, 7, "#1b1b1b"),
        "Neon Harvest": lambda: circle(200, 230, 110, "url(#g)") + "".join('<rect x="80" y="%d" width="240" height="%d" fill="#25063f"/>' % (230 + n * 20, 3 + n * 2) for n in range(6)) + "".join('<path d="M200 350 L%d 600" stroke="%s" stroke-width="2"/>' % (x, "#22e0ff") for x in range(-400, 801, 75)) + "".join('<path d="M0 %d H400" stroke="#22e0ff" stroke-width="2"/>' % (350 + n * n * 5) for n in range(8)),
        "Salt and Starlight": lambda: stars(dice, 90, "#fff") + path("M0 430 Q100 380 200 420 T400 400 V600 H0Z", "#16407d") + path("M170 420 q-6 -60 14 -96 a14 14 0 1 1 14 0 q12 40 4 96Z M212 420 q-8 -50 10 -84 a13 13 0 1 1 13 0 q14 36 8 84Z", light) + path("M90 70 L300 170 L96 82Z", "#fff"),
        "Murder at Low Tide": lambda: path("M250 130 L-40 60 V240Z", light, 'opacity=".5"') + path("M235 150 h40 l16 260 h-72Z", light) + '<rect x="229" y="112" width="52" height="40" fill="#111"/><rect x="228" y="215" width="58" height="40" fill="#8c2f2f"/><rect x="222" y="310" width="68" height="44" fill="#8c2f2f"/>' + ridge(dice, 415, 14, "#0c1415"),
        "Paper Lions": lambda: "".join(path("M200 250 L%s %s L%s %sZ" % (200 + 170 * math.cos(a), 250 + 170 * math.sin(a), 200 + 170 * math.cos(a + 0.36), 250 + 170 * math.sin(a + 0.36)), c) for a, c in ((n * 0.3927, light if n % 2 else "#ff8c1a") for n in range(16))) + path("M130 190 L270 190 L285 270 L200 350 L115 270Z", "#ffe9b0") + path("M182 285 h36 l-18 22Z", "#5c1a00") + circle(162, 245, 9, "#5c1a00") + circle(238, 245, 9, "#5c1a00"),
        "Goodbye Mister Comet": lambda: stars(dice, 40, "#fff") + path("M290 140 L20 420 L250 205Z M290 140 L120 470 L305 190Z", light, 'opacity=".55"') + circle(285, 150, 50, light) + circle(270, 142, 6, "#0a3d62") + circle(302, 142, 6, "#0a3d62") + path("M264 164 q22 22 44 0", "none", 'stroke="#0a3d62" stroke-width="5" stroke-linecap="round"') + ridge(dice, 500, 12, "#062a45"),
        "The Quiet Avalanche": lambda: path("M-20 460 L150 140 L240 290 L300 210 L430 460 V600 H-20Z", "#7f97a8") + path("M150 140 L95 245 L135 230 L160 262 L200 224Z M300 210 L265 260 L300 250 L330 268Z", light) + path("M-20 430 Q180 350 430 450 V600 H-20Z", light) + path("M205 402 l5 -16 l5 16Z", "#c1121f"),
        "Moonlight Repair Co": lambda: stars(dice, 50, "#fff", 380) + circle(200, 230, 105, light) + circle(165, 205, 16, "#7fd4e8") + circle(235, 265, 22, "#7fd4e8") + circle(222, 180, 9, "#7fd4e8") + path("M305 90 L325 100 L245 480 L222 474Z M245 80 L250 480", "none", 'stroke="#120a2e" stroke-width="8"') + "".join('<path d="M%d %d h34" stroke="#120a2e" stroke-width="6"/>' % (292 - n * 8, 125 + n * 38) for n in range(9)),
    }[title]()
    # The titles are lettered in a few different ways.
    fonts = ["font-family:sans-serif;font-weight:800;letter-spacing:-1px", "font-family:serif;font-weight:700", "font-family:sans-serif;font-weight:300;letter-spacing:5px;text-transform:uppercase", "font-family:monospace;font-weight:700;text-transform:uppercase"]
    font = fonts[len(title) % 4]
    size = {0: 42, 1: 42, 2: 31, 3: 33}[len(title) % 4]
    return """<body style="margin:0;width:%dpx;height:%dpx;position:relative;overflow:hidden;background:linear-gradient(#%s,color-mix(in srgb,#%s 78%%,%s))">
        <svg width="400" height="600" style="position:absolute"><defs><linearGradient id="g" x2="0" y2="1"><stop stop-color="#ffe14d"/><stop offset="1" stop-color="%s"/></linearGradient></defs>%s</svg>
        <div style="position:absolute;inset:55%% 0 0;background:linear-gradient(transparent,#%s 75%%)"></div>
        <div style="position:absolute;left:28px;right:28px;bottom:32px;color:#fff;line-height:1.05;font-size:%dpx;%s">%s</div>""" % (W, H, dark, dark, light, light, art, dark, size, font, title)


def main(out):
    os.makedirs(out, exist_ok=True)
    with sync_playwright() as p:
        browser = p.chromium.launch()
        page = browser.new_page(viewport={"width": W, "height": H}, device_scale_factor=1.5)
        for title, _, _, (dark, light) in world.SERIES + world.MOVIES:
            page.set_content(scene(title, dark, "#" + light))
            page.screenshot(path=os.path.join(out, title + ".jpg"), type="jpeg", quality=88)
        browser.close()


if __name__ == "__main__":
    main(sys.argv[1])
