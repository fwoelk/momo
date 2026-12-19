#!/usr/bin/env bash
# Runs tools/check-docs.sh on a small tree: every link form resolves, each kind of broken link is reported, links inside
# fenced code blocks are ignored; anchors, <img src>, the Mermaid rules and the filler phrases of pages for people are checked.
#   tools/test/check-docs-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
mkdir -p "$tmp/docs/img" "$tmp/docs/other"
printf 'x' > "$tmp/docs/img/a.png"
printf '# Section\n' > "$tmp/docs/other/page.md"

pass=0 fail=0

assert() {
    local name=$1; shift
    if "$@"; then
        pass=$((pass+1))
        echo "ok   $name"
    else
        fail=$((fail+1))
        echo "FAIL: $name"
    fi
}

cat > "$tmp/ok.md" <<'MD'
# Good
* [page](docs/other/page.md)
* [anchor](docs/other/page.md#section)
* [titled](docs/other/page.md "The page")
* ![image](docs/img/a.png)
* [external](https://example.com/x)
* [top](#good)
* [reference][ref]

[ref]: docs/other/page.md
MD
cat > "$tmp/docs/other/bad.md" <<'MD'
# Bad
* [missing page](nope.md)
* ![missing image](../img/nope.png)

[broken-ref]: also-nope.md
MD
cat > "$tmp/fenced.md" <<'MD'
# Fenced
```sh
curl -o out.md http://example.com/[not-a-link](nope.md)
```
```
[also](not-a-link.md)
```
MD

"$repo/tools/check-docs.sh" "$tmp/ok.md" > /dev/null 2>&1
assert "the good file passes" [ $? = 0 ]

out=$("$repo/tools/check-docs.sh" "$tmp/docs/other/bad.md" 2>&1)
code=$?
assert "the bad file fails" [ $code = 1 ]
assert "the missing page is reported" eval 'printf "%s\n" "$out" | grep -q "broken link: nope.md"'
assert "the missing image is reported" eval 'printf "%s\n" "$out" | grep -q "broken link: ../img/nope.png"'
assert "the broken reference is reported" eval 'printf "%s\n" "$out" | grep -q "broken link: also-nope.md"'
assert "exactly three broken links" [ "$(printf '%s\n' "$out" | grep -c 'broken link')" = 3 ]

"$repo/tools/check-docs.sh" "$tmp/fenced.md" > /dev/null 2>&1
assert "links inside code fences are ignored" [ $? = 0 ]


cat > "$tmp/docs/other/page.md" <<'MD'
# Page
## One turn at a time (the default)
## Cable mode and Wi-Fi mode
MD
cat > "$tmp/anchors.md" <<'MD'
# Anchors
* [heading](docs/other/page.md#one-turn-at-a-time-the-default)
* [second](docs/other/page.md#cable-mode-and-wi-fi-mode)
* [line](docs/other/page.md#L12)
* [here](#anchors)
* <img src="docs/img/a.png" width="10">
MD
"$repo/tools/check-docs.sh" "$tmp/anchors.md" > /dev/null 2>&1
assert "anchors to headings, line anchors and an existing <img> pass" [ $? = 0 ]

cat > "$tmp/bad-anchors.md" <<'MD'
# Bad anchors
* [gone](docs/other/page.md#no-such-heading)
* <img src="docs/img/nope.png">
MD
out=$("$repo/tools/check-docs.sh" "$tmp/bad-anchors.md" 2>&1)
assert "a missing anchor is reported" eval 'printf "%s\n" "$out" | grep -q "broken anchor: docs/other/page.md#no-such-heading"'
assert "a missing <img src> is reported" eval 'printf "%s\n" "$out" | grep -q "broken link: docs/img/nope.png"'

cat > "$tmp/mermaid.md" <<'MD'
# Mermaid
```mermaid
sequenceDiagram
    actor U
    participant A
    participant B
    A->>B: fine message
    A->>B: bad: colon
    Note over A,B: two participants
    A->>B: line<br/>break
```
```mermaid
classDiagram
    class IPort {
      <<interface>>
    }
```
MD
out=$("$repo/tools/check-docs.sh" "$tmp/mermaid.md" 2>&1)
assert "actor is reported" eval 'printf "%s\n" "$out" | grep -q "use participant"'
assert "a colon in a message is reported" eval 'printf "%s\n" "$out" | grep -q "mermaid.md:8: Mermaid: no colon"'
assert "a note over two participants is reported" eval 'printf "%s\n" "$out" | grep -q "attach a Note"'
assert "an HTML tag is reported" eval 'printf "%s\n" "$out" | grep -q "no HTML tags"'
assert "exactly four Mermaid findings (<<interface>> passes)" [ "$(printf '%s\n' "$out" | grep -c 'Mermaid')" = 4 ]

mkdir -p "$tmp/docs/users" "$tmp/docs/research"
printf '# Users\nThis seamless setup is simple.\n' > "$tmp/docs/users/x.md"
printf '# Research\nA seamless setup.\n' > "$tmp/docs/research/x.md"
out=$(DOCS_ROOT="$tmp" "$repo/tools/check-docs.sh" "$tmp/docs/users/x.md" 2>&1)
assert "a filler phrase on a page for people is reported" eval 'printf "%s\n" "$out" | grep -q "filler phrase: seamless"'
DOCS_ROOT="$tmp" "$repo/tools/check-docs.sh" "$tmp/docs/research/x.md" > /dev/null 2>&1
assert "research pages are not checked for filler" [ $? = 0 ]

echo "$pass passed, $fail failed"
[ "$fail" = 0 ]
