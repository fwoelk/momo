# Sourced by the build-*-package.sh scripts, which set $REPO, $PREFIX (the tarball's name), usage() and assemble() before, and by
# tools/build-xr-claw-installer.sh, which uses its parts for the DMG.
# build_package takes the repo paths to pack and the build script's arguments ([--output <dir>]); assemble <source dir> <package dir>
# arranges them. The package holds the tracked files as they are in the working tree, uncommitted changes included (then the name
# ends in -dirty); untracked files never. It refuses files that carry a secret and leaves the output folder as it was then.

# export_tracked <dir> <repo path>...: the tracked files as they are in the working tree, uncommitted changes included.
export_tracked() {
    local dir=$1 tree; shift
    # A commit of the working tree's tracked files when they differ from HEAD (git stash create), else HEAD.
    tree="$(git -C "$REPO" stash create)"
    [ -n "$tree" ] || tree=HEAD
    # Through a file, as set -e would miss a failing git archive in a pipe.
    git -C "$REPO" archive -o "$dir.tar" "$tree" "$@"
    mkdir -p "$dir"
    tar -xf "$dir.tar" -C "$dir"
}

# refuse_secrets <dir>: fails and names the files under <dir> that carry a secret.
refuse_secrets() {
    local dir=$1 f found fixed="$1.secrets"
    # The values from UserSettings/ (the token, the SSH target and its host), as fixed strings; key formats, as patterns.
    : > "$fixed"
    for f in OpenClawToken.txt OpenClawSsh.txt; do
        [ -f "$REPO/UserSettings/$f" ] && head -n 1 "$REPO/UserSettings/$f" | tr -d '[:space:]' | grep . >> "$fixed" || true
    done
    # The host of the SSH target alone (user@host:port without user and port), unless it is loopback.
    if [ -f "$REPO/UserSettings/OpenClawSsh.txt" ]; then
        head -n 1 "$REPO/UserSettings/OpenClawSsh.txt" | tr -d '[:space:]' | sed -E 's|^ssh://||; s|^[^@]*@||; s|:[0-9]+$||' | grep -vE '^(127\.|localhost$)' | grep . >> "$fixed" || true
    fi
    # The fixed values in binary files too; the key patterns only in text.
    found="$( { grep -rlF -f "$fixed" "$dir" || true; grep -rIlE 'sk-ant-[A-Za-z0-9_-]{10,}|sk-[A-Za-z0-9_-]{32,}|-----BEGIN [A-Z ]*PRIVATE KEY-----' "$dir" || true; } | sort -u | sed "s|$dir/||")"
    rm -f "$fixed"
    if [ -n "$found" ]; then
        echo "Not building: these package files carry a secret (a token, an SSH target or its host, an API key or a private key):" >&2
        echo "$found" | sed 's/^/  /' >&2
        return 1
    fi
}

build_package() {
    local paths=$1; shift
    local out="$REPO/dist"
    while [ $# -gt 0 ]; do
        case "$1" in
            --output) [ $# -ge 2 ] || usage; out="$2"; shift ;;
            *) usage ;;
        esac
        shift
    done

    local version name
    version="$(git -C "$REPO" describe --tags --dirty --always)"
    name="$PREFIX-$(echo "$version" | tr / -)"

    WORK="$(mktemp -d)"
    trap 'rm -rf "${WORK:?}"' EXIT
    mkdir -p "$WORK/pkg/$name"
    # shellcheck disable=SC2086  # a list of paths
    export_tracked "$WORK/src" $paths
    assemble "$WORK/src" "$WORK/pkg/$name"
    refuse_secrets "$WORK/pkg" 2> "$WORK/refused" || { sed "s|  $name/|  |" "$WORK/refused" >&2; exit 1; }

    COPYFILE_DISABLE=1 tar -czf "$WORK/$name.tar.gz" -C "$WORK/pkg" "$name"
    mkdir -p "$out"
    # One package of this kind in the output folder: the earlier ones go.
    find "$out" -maxdepth 1 -type f -name "$PREFIX-*.tar.gz" ! -name "$name.tar.gz" -exec rm -f {} +
    mv "$WORK/$name.tar.gz" "$out/$name.tar.gz"
    echo "$out/$name.tar.gz"
}
