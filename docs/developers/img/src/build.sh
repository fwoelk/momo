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
    perl -0pe 's{(<svg[^>]*>)}{$1<rect width="100%" height="100%" fill="white"/>}' "$tmp/$name.svg" > "../$name.svg"
done
rm -rf "$tmp"
