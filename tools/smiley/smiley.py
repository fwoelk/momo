#!/usr/bin/env python3
"""Render smiley textures for points in the PAD (pleasure, arousal, dominance) cube.

Reference faces are defined as parameter sets in Assets/Smiley/emotion_faces.json
(shared with the Unity runtime, see Assets/Scripts/SmileyFaces.cs), one set per
emotion model: the neutral face at (0, 0, 0), and faces that each stand for a
direction from neutral and look as designed at their own point. The face for any point (v, a, d) in [-1,1]^3 is a
blend of the parameters (not of the images) of all reference faces, weighted by
1 / angle^2 between the direction of the point and that of the face, so features
morph instead of cross-fading. Its expression, the difference from the neutral
face, is scaled by the distance of the point from neutral relative to the distance
of the reference face, up to MAX_STRENGTH. Russell's model has no dominance: with
its set the dominance is 0. See docs/adr/0007 and 0008.

Output is a 2048x1024 equirectangular texture for a Unity sphere, with the face
centred at u=0.25 like Assets/Smiley/SmileyTexture.png.

Usage:
  smiley.py                        render all reference smileys of both models
  smiley.py -0.4 0.6 0 [-o f]      render the smiley for one point
  smiley.py -m russell 0.2 0.6 0   the same with the faces of Russell's model
"""
import argparse
import json
import math
import subprocess
import tempfile
from pathlib import Path

HERE = Path(__file__).parent
DEFAULT_OUT = HERE.parent.parent / "Assets" / "Smiley" / "Emotions"
FACES_JSON = HERE.parent.parent / "Assets" / "Smiley" / "emotion_faces.json"
W, H = 2048, 1024
CX, CY = 512, 512           # face centre in texture pixels
BG, INK, WHITE = "#FFD600", "#1E1400", "#FFFFFF"
LINE = 18                   # stroke width of eyebrows and mouth
# Slight asymmetries, the same for every emotion, make the face imperfect and more human.
# Per side (-1 = left in the texture, 1 = right):
BROW_ASYM = {-1: (6, 0.08), 1: (-4, -0.06)}         # extra raise (pixels) and tilt (brow_tilt units)
EYE_ASYM = {-1: (1, 0, 1), 1: (0.94, 3, 0.92)}      # width factor, drop (pixels), lid opening factor
MOUTH_SLANT = 5             # the left corner is this much lower and the right one higher
MOUTH_SKEW = 10             # shift of the middle of the lips to the right
KEYS = ("brow_tilt", "brow_raise", "brow_arch", "eye_top", "eye_bottom",
        "mouth_width", "mouth_curve", "mouth_open", "mouth_slant", "mouth_round")
MODELS = ("plutchik", "russell")   # the sets of reference faces in the JSON
MAX_STRENGTH = 1.5          # how far an expression is exaggerated beyond the reference face
BROW_RAISE_RANGE = (-30, 34)
MIN_MOUTH_WIDTH = 50


def load_faces(model="plutchik"):
    data = json.loads(FACES_JSON.read_text())
    return {tuple(float(c) for c in f["pad"]): f for f in data[model]}


def bound(params):
    """Limit the parameters to what can be drawn, whatever the face: features stay on the face."""
    params["brow_raise"] = max(BROW_RAISE_RANGE[0], min(BROW_RAISE_RANGE[1], params["brow_raise"]))
    params["mouth_width"] = max(MIN_MOUTH_WIDTH, params["mouth_width"])
    params["mouth_round"] = max(0, min(1, params["mouth_round"]))
    if params["eye_top"] < params["eye_bottom"]:   # the lids never cross: a closed eye at most
        params["eye_top"] = params["eye_bottom"] = (params["eye_top"] + params["eye_bottom"]) / 2
    return params


def interpolate(faces, v, a, d):
    """The face of the PAD point (v, a, d): which face by its direction, how strong by its distance."""
    neutral = faces[(0.0, 0.0, 0.0)]
    params = {k: float(neutral.get(k, 0)) for k in KEYS}
    distance = math.sqrt(v * v + a * a + d * d)
    if distance < 1e-6:
        return params
    weights = {}
    for key in faces:
        design = math.sqrt(sum(c * c for c in key))   # the distance at which the face looks as designed
        if design == 0:
            continue
        # angle between the directions, exact also for small angles
        cross = (a * key[2] - d * key[1], d * key[0] - v * key[2], v * key[1] - a * key[0])
        angle = math.atan2(math.sqrt(sum(c * c for c in cross)), v * key[0] + a * key[1] + d * key[2])
        if angle < 1e-6:                              # in the direction of a reference face: that face alone
            weights = {key: 1.0}
            break
        weights[key] = angle ** -2
    total = sum(weights.values())
    for key, weight in weights.items():
        strength = min(MAX_STRENGTH, distance / math.sqrt(sum(c * c for c in key)))
        for k in KEYS:
            params[k] += weight / total * strength * (faces[key].get(k, 0) - neutral.get(k, 0))
    return bound(params)


def face_svg(p):
    # ported to C# in Assets/Scripts/SmileyRasterizer.cs; keep both in sync
    s = []
    # eyebrows: quadratic stroke from inner to outer end
    for side in (-1, 1):
        extra_raise, extra_tilt = BROW_ASYM[side]
        base = CY - 185 - p["brow_raise"] - extra_raise
        tilt = 28 * (p["brow_tilt"] + extra_tilt)
        x_in, x_out = CX + side * 50, CX + side * 140
        y_in, y_out = base - tilt, base + tilt
        cx, cy = (x_in + x_out) / 2, (y_in + y_out) / 2 - 2 * p["brow_arch"]
        s.append(f'<path d="M{x_in},{y_in} Q{cx},{cy} {x_out},{y_out}" '
                 f'fill="none" stroke="{INK}" stroke-width="{LINE}" stroke-linecap="round"/>')
    # eyes: white region between upper and lower lid curve with a pupil clipped to it;
    # the outline keeps a closed eye visible
    for side in (-1, 1):
        size, drop, opening = EYE_ASYM[side]
        ex, ey, ew = CX + side * 92, CY - 80 + drop, 40 * size
        k = 0.6 * ew
        top, bot = ey - 0.67 * opening * p["eye_top"], ey - 0.67 * opening * p["eye_bottom"]
        eye = (f'M{ex - ew},{ey} C{ex - k},{top} {ex + k},{top} {ex + ew},{ey} '
               f'C{ex + k},{bot} {ex - k},{bot} {ex - ew},{ey} Z')
        py = ey - 0.25 * opening * (p["eye_top"] + p["eye_bottom"])   # midway between the lid peaks
        clip = f"eye{abs(hash(eye))}"
        s.append(f'<clipPath id="{clip}"><path d="{eye}"/></clipPath>'
                 f'<path d="{eye}" fill="{WHITE}"/>'
                 f'<circle cx="{ex}" cy="{py}" r="17" fill="{INK}" clip-path="url(#{clip})"/>'
                 f'<path d="{eye}" fill="none" stroke="{INK}" stroke-width="14" stroke-linejoin="round"/>')
    # mouth: upper and lower lip curves between the two corners. Each is the quadratic curve through the middle
    # of the lip, written as a cubic; mouth_round moves its control points out to the corners, which turns the
    # mouth from two arcs into an oval.
    mw, curve, gap = p["mouth_width"], p["mouth_curve"], p["mouth_open"]
    my = CY + 90 - curve / 2 + 0.25 * gap   # an opening mouth moves down, away from the eyes
    slant = MOUTH_SLANT + p.get("mouth_slant", 0)   # mouth_slant pulls the right corner up and the left one down
    lx, ly, rx, ry, mx = CX - mw, my + slant, CX + mw, my - slant, CX + MOUTH_SKEW
    rnd = p.get("mouth_round", 0)
    cl, cr = lx + (1 - rnd) * 2 / 3 * (mx - lx), rx + (1 - rnd) * 2 / 3 * (mx - rx)

    def lip(c, back=False, dy=0):
        yl, yr = ly + 2 / 3 * (my + c - ly) + dy, ry + 2 / 3 * (my + c - ry) + dy
        return f'C{cr},{yr} {cl},{yl} {lx},{ly + dy}' if back else f'C{cl},{yl} {cr},{yr} {rx},{ry + dy}'
    mouth = f'M{lx},{ly} {lip(curve)} {lip(curve + 2 * gap, back=True)} Z'
    s.append(f'<path d="{mouth}" fill="{INK}" stroke="{INK}" stroke-width="{LINE}" stroke-linejoin="round"/>')
    # upper teeth: band below the upper lip, clipped to the mouth; grows with the opening, hidden in a round mouth
    # (the id is derived from the path so several inline SVGs on one page cannot clash)
    th = min(0.6 * gap, 50) * (1 - rnd)
    clip = f"mouth{abs(hash(mouth))}"
    s.append(f'<clipPath id="{clip}"><path d="{mouth}"/></clipPath>'
             f'<path d="M{lx},{ly} {lip(curve)} '
             f'L{rx},{ry + th} {lip(curve, back=True, dy=th)} Z" '
             f'fill="{WHITE}" clip-path="url(#{clip})"/>')
    s.append(f'<path d="{mouth}" fill="none" stroke="{INK}" stroke-width="{LINE}" stroke-linejoin="round"/>')
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{H}">'
            f'<rect width="{W}" height="{H}" fill="{BG}"/>{"".join(s)}</svg>')


def render(params, out):
    out.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile("w", suffix=".svg") as f:
        f.write(face_svg(params))
        f.flush()
        subprocess.run(["inkscape", f.name, "--export-type=png", f"--export-filename={out}"],
                       check=True, capture_output=True)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("pad", nargs="*", type=float, help="pleasure arousal dominance in [-1,1]")
    ap.add_argument("-m", "--model", choices=MODELS, default="plutchik", help="whose reference faces to use for a point")
    ap.add_argument("-o", "--out", type=Path)
    args = ap.parse_args()
    if not args.pad:
        for key, face in load_faces("plutchik").items():
            # named after the point if it is a corner or the centre of the cube, else after the label
            on_grid = all(c in (-1, 0, 1) for c in key)
            out = DEFAULT_OUT / f"Smiley_{'_'.join(f'{c:g}' for c in key) if on_grid else face['label']}.png"
            render(face, out)
            print(f"{out}  ({face['label']})")
        for face in load_faces("russell").values():
            out = DEFAULT_OUT / f"Russell_{face['label']}.png"
            render(face, out)
            print(out)
        return
    if len(args.pad) != 3 or not all(-1 <= c <= 1 for c in args.pad):
        ap.error("expected three values in [-1,1]: pleasure arousal dominance")
    if args.model == "russell":
        args.pad[2] = 0.0   # Russell's model has no dominance
    out = args.out or DEFAULT_OUT / "{}_{:.2f}_{:.2f}_{:.2f}.png".format(
        "Russell" if args.model == "russell" else "Smiley", *args.pad)
    render(interpolate(load_faces(args.model), *args.pad), out)
    print(out)


if __name__ == "__main__":
    main()
