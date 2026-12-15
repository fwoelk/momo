# Sourced by the build-*-package.sh scripts, which set $REPO, $PREFIX (the tarball's name), usage() and assemble() before.
# build_package takes the repo paths to pack and the build script's arguments ([--output <dir>]); assemble <source dir> <package dir>
# arranges them. The package holds the tracked files as they are in the working tree, uncommitted changes included (then the name
# ends in -dirty); untracked files never. It refuses files that carry a secret and leaves the output folder as it was then.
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

    local version name tree
    version="$(git -C "$REPO" describe --tags --dirty --always)"
    name="$PREFIX-$(echo "$version" | tr / -)"
    # A commit of the working tree's tracked files when they differ from HEAD (git stash create), else HEAD.
    tree="$(git -C "$REPO" stash create)"
    [ -n "$tree" ] || tree=HEAD

    WORK="$(mktemp -d)"
    trap 'rm -rf "${WORK:?}"' EXIT
    mkdir -p "$WORK/src" "$WORK/pkg/$name"
    # Through a file, as set -e would miss a failing git archive in a pipe.
    # shellcheck disable=SC2086  # a list of paths
    git -C "$REPO" archive -o "$WORK/src.tar" "$tree" $paths
    tar -xf "$WORK/src.tar" -C "$WORK/src"
    assemble "$WORK/src" "$WORK/pkg/$name"

    # Secrets: the values from UserSettings/ (the token, the SSH target and its host), as fixed strings; key formats, as patterns.
    local f found
    : > "$WORK/fixed"
    for f in OpenClawToken.txt OpenClawGatewaySsh.txt; do
        [ -f "$REPO/UserSettings/$f" ] && head -n 1 "$REPO/UserSettings/$f" | tr -d '[:space:]' | grep . >> "$WORK/fixed" || true
    done
    # The host of the SSH target alone (user@host:port without user and port), unless it is loopback.
    if [ -f "$REPO/UserSettings/OpenClawGatewaySsh.txt" ]; then
        head -n 1 "$REPO/UserSettings/OpenClawGatewaySsh.txt" | tr -d '[:space:]' | sed -E 's|^ssh://||; s|^[^@]*@||; s|:[0-9]+$||' | grep -vE '^(127\.|localhost$)' | grep . >> "$WORK/fixed" || true
    fi
    found="$( { grep -rIlF -f "$WORK/fixed" "$WORK/pkg" || true; grep -rIlE 'sk-ant-[A-Za-z0-9_-]{10,}|sk-[A-Za-z0-9_-]{32,}|-----BEGIN [A-Z ]*PRIVATE KEY-----' "$WORK/pkg" || true; } | sort -u | sed "s|$WORK/pkg/$name/||")"
    if [ -n "$found" ]; then
        echo "Not building: these package files carry a secret (a token, an SSH target or its host, an API key or a private key):" >&2
        echo "$found" | sed 's/^/  /' >&2
        exit 1
    fi

    COPYFILE_DISABLE=1 tar -czf "$WORK/$name.tar.gz" -C "$WORK/pkg" "$name"
    mkdir -p "$out"
    # One package of this kind in the output folder: the earlier ones go.
    find "$out" -maxdepth 1 -type f -name "$PREFIX-*.tar.gz" ! -name "$name.tar.gz" -exec rm -f {} +
    mv "$WORK/$name.tar.gz" "$out/$name.tar.gz"
    echo "$out/$name.tar.gz"
}
