#!/bin/sh
# Builds the OpenClaw Server package for other sites from this checkout: dist/xr-claw-openclaw-server-<version>.tar.gz (#324, ADR 0030).
# <version> is `git describe --tags --dirty --always`, e.g. v0.5.0, v0.5.0-3-g1a2b3c4 or v0.5.0-3-g1a2b3c4-dirty.
#
#   tools/build-openclaw-server-package.sh [--output <dir>]
#
# The tarball holds one folder, xr-claw-openclaw-server-<version>/, with install.sh, openclaw.template.json and README.md (from
# openclaw-server-package/), the OpenClaw plugin (openclaw-plugin/) and the persona core (agent/): the tracked files as they are in
# the working tree, uncommitted changes included (then the name ends in -dirty); untracked files never. It replaces the
# package that was in the output folder, so dist/ holds one, which is committed (docs/agents/release.md). It refuses files
# that carry a secret: the token or the OpenClaw Server SSH target from UserSettings/ or its host, an Anthropic or
# OpenAI API key, or a private key. It leaves the output folder as it was then.
set -e

usage() { echo "usage: $0 [--output <dir>]" >&2; exit 2; }

REPO="$(cd "$(dirname "$0")/.." && pwd)"
PREFIX=xr-claw-openclaw-server
assemble() {
    cp -R "$1/openclaw-server-package/." "$2/"
    cp -R "$1/agent" "$1/openclaw-plugin" "$2/"
}
. "$REPO/tools/package.sh"
build_package "openclaw-server-package agent openclaw-plugin" "$@"
