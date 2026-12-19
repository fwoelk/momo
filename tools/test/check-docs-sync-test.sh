#!/usr/bin/env bash
# Runs tools/check-docs-sync.sh on a copy in a small tree: matching lists pass; a tab or tool missing from the docs, or documented
# but gone from the code, is reported.
#   tools/test/check-docs-sync-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
mkdir -p "$tmp/tools" "$tmp/Assets/UI" "$tmp/docs/users" "$tmp/openclaw-plugin"
cp "$repo/tools/check-docs-sync.sh" "$tmp/tools/"

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}

cat > "$tmp/Assets/UI/SettingsWindow.uxml" <<'X'
<ui:Label name="GeneralTab" class="tab" text="General" />
<ui:Label name="VadTab" class="tab" text="VAD" />
<ui:Label name="Title" text="Model" />
X
printf '# Settings window\n## General\ntext\n## VAD\ntext\n' > "$tmp/docs/users/settings.md"
printf '{"contracts": {"tools": ["look", "gesture"]}}' > "$tmp/openclaw-plugin/openclaw.plugin.json"
printf '# p\n## Tools\n| Tool | Purpose |\n| --- | --- |\n| `look()` | x |\n| `gesture(name)` | y |\n## Routes\n| `GET /x` | z |\n' > "$tmp/openclaw-plugin/README.md"

"$tmp/tools/check-docs-sync.sh" > /dev/null 2>&1
assert "matching lists pass" [ $? = 0 ]

printf '# Settings window\n## General\ntext\n## Diagnostics\ntext\n' > "$tmp/docs/users/settings.md"
printf '{"contracts": {"tools": ["look", "gesture", "scroll_workspace_item"]}}' > "$tmp/openclaw-plugin/openclaw.plugin.json"
out=$("$tmp/tools/check-docs-sync.sh" 2>&1)
code=$?
assert "mismatches fail" [ $code = 1 ]
assert "an undocumented tab is reported" eval 'printf "%s\n" "$out" | grep -q "settings tab VAD is not documented"'
assert "a documented tab that is gone is reported" eval 'printf "%s\n" "$out" | grep -q "settings tab Diagnostics, which no longer exists"'
assert "an undocumented tool is reported" eval 'printf "%s\n" "$out" | grep -q "plugin tool scroll_workspace_item is not documented"'

echo "$pass passed, $fail failed"
[ "$fail" = 0 ]
