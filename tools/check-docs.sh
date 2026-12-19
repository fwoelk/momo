#!/usr/bin/env bash
# Fails when a tracked .md file breaks one of the mechanical documentation rules (CODING_STANDARDS.md, "Documentation"):
#   - a relative Markdown link, image, reference definition or <img src> does not resolve to a file or directory;
#   - a link's #anchor names no heading of the target Markdown file (GitHub's heading slugs; line anchors #L12 pass);
#   - a Mermaid block breaks the "Diagrams" rules of AGENTS.md (actor, rect rgb, HTML tags, Note over two participants,
#     a colon, double dash, equals sign or quotation mark in a message's text);
#   - a page for people (README.md, CONTRIBUTING.md, docs/README.md, docs/Installation.md, docs/users/, docs/operations/,
#     docs/developers/, the package READMEs) uses a filler phrase of the list below.
# Fenced code blocks are skipped, except that Mermaid blocks are checked. External URLs are ignored. DOCS_ROOT (default: the
# repository) is the folder the paths of the pages for people are relative to.
#   tools/check-docs.sh [files...]     (default: every tracked .md file)
set -uo pipefail
cd "$(dirname "$0")/.." || exit 1

files=()
if [ "$#" -gt 0 ]; then
    files=("$@")
else
    while IFS= read -r f; do files+=("$f"); done < <(git ls-files '*.md')
fi
[ "${#files[@]}" -gt 0 ] || exit 0

python3 -I - "${files[@]}" <<'PY'
import os, re, sys

FILLER = ["seamless", "seamlessly", "leverage", "leverages", "robust", "cutting-edge", "state-of-the-art", "delve",
          "it is worth noting", "it's worth noting", "please note", "in order to", "simply", "effortless", "effortlessly",
          "powerful", "comprehensive"]
FOR_PEOPLE = re.compile(r"^(README\.md|CONTRIBUTING\.md|docs/README\.md|docs/Installation\.md|docs/(users|operations|developers)/[^/]+\.md"
                        r"|openclaw-plugin/README\.md|openclaw-server-package/README\.md|xr-claw-server-package/README\.md)$")
MESSAGE = re.compile(r"^\s*[\w.]+\s*(-{1,2}>>|-{1,2}>|-{1,2}x|-{1,2}\))\s*[+-]?[\w.]+\s*:(.*)$")

def split(text):
    """The lines outside fences, and the Mermaid blocks as (first line number, lines)."""
    prose, blocks, fence, block = [], [], None, None
    for n, line in enumerate(text.split("\n"), 1):
        m = re.match(r"^\s*(```|~~~)\s*(\w*)", line)
        if m and fence is None:
            fence = m.group(1)
            if m.group(2) == "mermaid":
                block = (n + 1, [])
            continue
        if m and line.strip().startswith(fence):
            fence = None
            if block:
                blocks.append(block)
            block = None
            continue
        if fence is None:
            prose.append((n, line))
        elif block:
            block[1].append(line)
    return prose, blocks

def slug(heading):
    s = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", heading)
    s = re.sub(r"<[^>]+>|[`*]", "", s).strip().lower()
    s = re.sub(r"[^\w\- ]", "", s)
    return s.replace(" ", "-")

anchors_cache = {}
def anchors(path):
    if path not in anchors_cache:
        found, seen = set(), {}
        prose, _ = split(open(path, encoding="utf-8").read())
        for _, line in prose:
            m = re.match(r"^#{1,6}\s+(.*?)\s*#*\s*$", line)
            if m:
                s = slug(m.group(1))
                found.add(s if s not in seen else f"{s}-{seen[s]}")
                seen[s] = seen.get(s, 0) + 1
        for name in re.findall(r'<a\s+(?:name|id)="([^"]+)"', "\n".join(l for _, l in prose)):
            found.add(name)
        anchors_cache[path] = found
    return anchors_cache[path]

failed = False
def report(path, n, what):
    global failed
    failed = True
    print(f"{path}:{n}: {what}", file=sys.stderr)

for path in sys.argv[1:]:
    if not os.path.isfile(path):
        continue
    folder = os.path.dirname(path)
    prose, blocks = split(open(path, encoding="utf-8").read())
    for n, line in prose:
        targets = re.findall(r"\]\(([^)]+)\)", line) + re.findall(r'<img\s[^>]*src="([^"]+)"', line)
        m = re.match(r"^\s*\[[^\]]+\]:\s*(\S+)", line)
        if m:
            targets.append(m.group(1))
        for target in targets:
            target = re.sub(r"""\s+["'].*$""", "", target.strip()).strip("<>")
            if re.match(r"^(https?|mailto|ftp):", target):
                continue
            file, _, anchor = target.partition("#")
            resolved = os.path.normpath(os.path.join(folder, file)) if file else path
            if file and not os.path.exists(resolved):
                report(path, n, f"broken link: {target}")
            elif anchor and not re.fullmatch(r"L\d+(-L?\d+)?", anchor) and resolved.endswith(".md") and os.path.isfile(resolved) and anchor not in anchors(resolved):
                report(path, n, f"broken anchor: {target}")
    for first, lines in blocks:
        for i, line in enumerate(lines):
            n = first + i
            bare = re.sub(r"<<\w+>>", "", line)
            if re.match(r"^\s*actor\b", line):
                report(path, n, "Mermaid: use participant, not actor")
            if "rect rgb" in line:
                report(path, n, "Mermaid: no rect rgb shading")
            if re.search(r"</?[a-zA-Z][a-zA-Z0-9]*(\s[^>]*)?/?>", bare):
                report(path, n, "Mermaid: no HTML tags")
            if re.match(r"^\s*Note\s+(over|left of|right of)\s+[^:]*,", line):
                report(path, n, "Mermaid: attach a Note to one participant")
            m = MESSAGE.match(line)
            if m and re.search(r':|--|=|"', m.group(2)):
                report(path, n, "Mermaid: no colon, double dash, equals sign or quotation mark in a message")
    if FOR_PEOPLE.match(os.path.relpath(os.path.abspath(path), os.environ.get("DOCS_ROOT", os.getcwd()))):
        for n, line in prose:
            for phrase in FILLER:
                if re.search(r"(?<![\w-])" + re.escape(phrase) + r"(?![\w-])", line, re.I):
                    report(path, n, f"filler phrase: {phrase}")

sys.exit(1 if failed else 0)
PY
