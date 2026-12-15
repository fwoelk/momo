#!/usr/bin/env bash
# Runs tools/check-docs.sh on a small tree: every link form resolves, each kind of broken link is reported,
# and links inside fenced code blocks are ignored.
#   tools/test/check-docs-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
mkdir -p "$tmp/docs/img" "$tmp/docs/other"
printf 'x' > "$tmp/docs/img/a.png"
printf 'x' > "$tmp/docs/other/page.md"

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

echo "$pass passed, $fail failed"
[ "$fail" = 0 ]
