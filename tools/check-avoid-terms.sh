#!/usr/bin/env bash
# Fails when a file name, or a type declared in a staged C# file, uses a multi-word term that a GLOSSARY.md `_Avoid_:` line forbids
# ("stage row" matches StageRow, StatusStageRow.uxml). Single words are not checked: "scene" or "canvas" are Unity's own words. A name that
# holds the avoided term only inside a glossary term passes ("log window" in AffectLogWindowTests: the term is "Affect log window").
# Terms qualified with "(alone...)" match only when a file stem or declared type name equals the avoided term by itself ("LogWindow.cs"
# fails, "XrClawConfig.cs" and "start-xr-claw-services.sh" pass).
#   tools/check-avoid-terms.sh [files...]     (default: the files staged in git)
set -uo pipefail
cd "$(dirname "$0")/.." || exit 1
glossary=${GLOSSARY:-GLOSSARY.md}
[ -f "$glossary" ] || exit 0

# Mark "(alone...)" without adding a space before stripping parentheticals (which may contain commas), so single-word "(alone)"
# entries stay single-word and are filtered out by `grep ' '`.
terms=$(grep '^_Avoid_:' "$glossary" \
    | sed 's/^_Avoid_: *//; s/ *([Aa]lone[^)]*)/@@ALONE@@/g; s/([^)]*)//g' \
    | tr ',' '\n' \
    | sed 's/^ *//; s/ *$//' \
    | grep ' ' \
    | tr 'A-Z' 'a-z' \
    | sort -u)
[ -n "$terms" ] || exit 0
# The glossary's own terms, squeezed like the names: a name keeps an avoided term only outside them.
known=$(grep -oE '^\*\*[^*]+\*\*' "$glossary" | tr -d '*' | tr 'A-Z' 'a-z' | tr -d ' _.-' | grep -v '^$')

if [ "$#" -gt 0 ]; then files=("$@"); else
    files=(); while IFS= read -r f; do files+=("$f"); done < <(git diff --cached --name-only --diff-filter=ACMR)
fi

bad=0
for f in ${files[@]+"${files[@]}"}; do   # bash 3.2 calls an empty array unbound under set -u
    [ "$f" = "$glossary" ] && continue
    case "$f" in docs/*|*.md) continue ;; esac   # prose may name an avoided term
    base=$(basename "$f")
    names=$base
    stems=${base%.*}
    case "$f" in *.cs)
        types=$(grep -hoE '\b(class|struct|enum|interface) +[A-Za-z0-9_]+' "$f" 2>/dev/null || true)
        if [ -n "$types" ]; then
            names="$names
$types"
            stems="$stems
$(sed -E 's/^(class|struct|enum|interface) +//' <<<"$types")"
        fi
    ;; esac
    squeezed=$(tr 'A-Z' 'a-z' <<<"$names" | tr -d ' _.-')
    squeezed_stems=$(tr 'A-Z' 'a-z' <<<"$stems" | tr -d ' _.-')
    while IFS= read -r raw; do
        alone=0
        term=$raw
        case "$raw" in *@@alone@@) alone=1; term=${raw%@@alone@@} ;; esac
        key=${term// /}
        if [ "$alone" = 1 ]; then
            if grep -qxF -- "$key" <<<"$squeezed_stems"; then
                echo "check-avoid-terms: $f is named with '$term' alone, which GLOSSARY.md says to avoid."
                bad=1
            fi
            continue
        fi
        rest=$squeezed
        while IFS= read -r own; do
            [ -n "$own" ] && [ "$own" != "${own#*"$key"}" ] && rest=${rest//"$own"/}
        done <<<"$known"
        if grep -qF -- "$key" <<<"$rest"; then
            echo "check-avoid-terms: $f is named with '$term', which GLOSSARY.md says to avoid."
            bad=1
        fi
    done <<<"$terms"
done
exit "$bad"
