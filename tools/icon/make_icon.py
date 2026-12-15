#!/usr/bin/env python3
"""Builds the XR Claw launcher icon: the app's smiley with the trust emotion and a lobster claw, on a dark background.

Writes Assets/Icons/icon.png (legacy), icon_foreground.png and icon_background.png (the adaptive layers), 1024 px each.
Needs inkscape. The face is smiley_trust_app.png, a render of the app's smiley set to the trust emotion.

    python3 tools/icon/make_icon.py
"""
import base64
import subprocess
import tempfile
from pathlib import Path

OUT = Path(__file__).resolve().parents[2] / "Assets" / "Icons"
DARK = "#050810"
RED, SHELL, OUTLINE, LIGHT = "#e3242e", "#b3141f", "#7a0f17", "#ff7a72"

# The trust smiley as the app draws it: rendered from the running scene with a temporary orthographic camera,
# 2048 px with a transparent background, scaled down to 1024. The sphere fills 98.7% of the frame.
# The face disc has its centre at (575, 445) and radius 245 in the 1024 px icon.
FACE_PNG = base64.b64encode((Path(__file__).parent / "smiley_trust_app.png").read_bytes()).decode()
FACE = f"""
<clipPath id="disc"><circle cx="575" cy="445" r="245"/></clipPath>
<image clip-path="url(#disc)" x="{575 - 245 / 0.987}" y="{445 - 245 / 0.987}" width="{2 * 245 / 0.987}" height="{2 * 245 / 0.987}"
       href="data:image/png;base64,{FACE_PNG}"/>"""

# The claw group is placed at (345, 640), turned 28 degrees anticlockwise and scaled so that, with the face, the whole
# artwork (scaled by ARTWORK_SCALE around the centre) stays inside Android's adaptive safe circle: 66 dp of the 108 dp
# layer, a radius of about 313 px at 1024.
ARTWORK_SCALE = 0.92

# A cartoon lobster claw with the opening to the right: jointed arm, round palm, hooked finger and thumb with teeth.
HEAD = ("M-70 70 C-125 30 -120 -80 -80 -140 C-45 -195 40 -205 95 -165 C112 -152 110 -130 92 -126 "
        "C50 -128 10 -110 8 -70 C6 -45 25 -35 50 -45 C70 -52 95 -62 112 -82 C128 -100 135 -75 128 -50 "
        "C122 -10 100 50 55 85 C20 105 -35 100 -70 70 Z")
CLAW = f"""
<g transform="translate(345 640) rotate(-28) scale(0.74)" stroke-linejoin="round" stroke-linecap="round">
  <path d="M-62 70 L-40 175 Q-5 195 30 175 L40 80 Z" fill="{RED}" stroke="{OUTLINE}" stroke-width="22"/>
  <path d="M-52 120 Q-18 138 20 120 M-46 152 Q-12 170 26 152" fill="none" stroke="{OUTLINE}" stroke-width="10"/>
  <path d="{HEAD}" fill="{RED}" stroke="#f6f4f4" stroke-width="40"/>
  <path d="{HEAD}" fill="{RED}" stroke="{OUTLINE}" stroke-width="22"/>
  <path d="M-62 62 C-20 98 40 94 68 50 C95 10 108 -20 122 -50 C118 20 90 80 40 92 C0 100 -40 92 -62 62 Z" fill="{SHELL}" stroke="none"/>
  <path d="M62 -126 L50 -106 L82 -122 M30 -118 L24 -98 L50 -120 M72 -58 L84 -76 L94 -62 M42 -47 L54 -66 L66 -52" fill="#fde7e1" stroke="{OUTLINE}" stroke-width="6"/>
  <path d="M-98 -20 C-100 -90 -60 -150 -10 -168" fill="none" stroke="{LIGHT}" stroke-width="16" opacity=".9"/>
  <ellipse cx="-80" cy="12" rx="9" ry="16" fill="{LIGHT}" stroke="none"/>
</g>"""

def svg(include_background, include_artwork):
    background = f'<rect width="1024" height="1024" fill="{DARK}"/>' if include_background else ""
    artwork = (f'<g transform="translate(512 512) scale({ARTWORK_SCALE}) translate(-512 -512)">{FACE}{CLAW}</g>'
               if include_artwork else "")
    return f"""<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="1024" viewBox="0 0 1024 1024">
{background}
{artwork}
</svg>"""

def render(markup, name):
    with tempfile.TemporaryDirectory() as d:
        src = Path(d) / "i.svg"
        src.write_text(markup)
        subprocess.run(["inkscape", str(src), "-o", str(OUT / name), "-w", "1024", "-h", "1024"], check=True, capture_output=True)

OUT.mkdir(parents=True, exist_ok=True)
render(svg(include_background=True, include_artwork=True), "icon.png")
render(svg(include_background=False, include_artwork=True), "icon_foreground.png")
render(svg(include_background=True, include_artwork=False), "icon_background.png")
