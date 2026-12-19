#!/usr/bin/env bash
# Builds the SVG figures in docs/developers/img from the TikZ sources here (adapted from the AIVR 2027 paper).
# Needs a TeX installation with latex and dvisvgm.
set -euo pipefail
cd "$(dirname "$0")"
tmp=$(mktemp -d)
for src in *.tikz.tex; do
    name=${src%.tikz.tex}
    case $name in   # all shown about 670 pt (900 px) wide, close to the width of a GitLab page
        affect-engine) zoom=2.2 ;;
        deployment) zoom=2 ;;
        *) zoom=1.35 ;;
    esac
    cat > "$tmp/$name.tex" <<TEX
\documentclass[border=4pt]{standalone}
\usepackage{mathptmx}
\def\pgfsysdriver{pgfsys-dvisvgm.def}
\usepackage{tikz}
\usetikzlibrary{positioning,fit}
\setlength{\columnwidth}{252pt}
\begin{document}
\input{$PWD/$src}
\end{document}
TEX
    (cd "$tmp" && latex -interaction=nonstopmode -halt-on-error "$name.tex" >/dev/null && dvisvgm --zoom=$zoom --no-fonts --exact-bbox -o "$name.svg" "$name.dvi" 2>/dev/null)
    # a white background, so the black lines stay readable in dark mode
    # with a white background over the whole viewBox (dvisvgm --exact-bbox does not start it at 0 0), 3 pt larger on every side, so
    # the outer lines are not cut off
    python3 -I - "$tmp/$name.svg" "../$name.svg" <<'PY'
import re, sys
svg = open(sys.argv[1]).read()
head = re.search(r"<svg[^>]*>", svg).group(0)
x, y, w, h = map(float, re.search(r"viewBox='([^']+)'", head).group(1).split())
pad = 3
box = f"{x - pad:.6f} {y - pad:.6f} {w + 2 * pad:.6f} {h + 2 * pad:.6f}"
new = re.sub(r"viewBox='[^']+'", f"viewBox='{box}'", head)
for attr, size in (("width", w), ("height", h)):
    new = re.sub(attr + r"='([\d.]+)pt'", lambda v: f"{attr}='{float(v.group(1)) * (size + 2 * pad) / size:.6f}pt'", new)
x0, y0, w0, h0 = box.split()
rect = f'<rect x="{x0}" y="{y0}" width="{w0}" height="{h0}" fill="white"/>'
open(sys.argv[2], "w").write(svg.replace(head, new + rect, 1))
PY
done
rm -rf "$tmp"
