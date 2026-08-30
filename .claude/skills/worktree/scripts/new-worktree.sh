#!/bin/sh
# Create a git worktree for LSCore work: branched off the right base (the
# current advance/* branch, not main), with the gitignored bits a fresh
# checkout would otherwise be missing.
#
# Usage: new-worktree.sh <branch> [--base <ref>] [--path <dir>] [--no-fetch]
#        new-worktree.sh --here          (set up the current checkout in place)

set -e

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
# .claude/skills/worktree/scripts -> repo root
MAIN_REPO="$(git -C "$SCRIPT_DIR" worktree list --porcelain | head -1 | sed 's/^worktree //')"

usage() {
    echo "Usage: $0 <branch> [--base <ref>] [--path <dir>] [--no-fetch]"
    echo "       $0 --here"
    echo ""
    echo "  <branch>  Existing branch to check out, or a new one to create."
    echo "            Conventionally feature/<topic>, bugfix/<topic> or hotfix/X.Y.Z.N."
    echo "  --base    Ref to branch from. Default: the current advance/* branch,"
    echo "            or the highest advance/* on origin, else main."
    echo "  --path    Worktree directory. Default: ../lscore-<last segment of branch>."
    echo "  --no-fetch  Skip 'git fetch origin' (offline)."
    exit 1
}

# Work branches are cut from the advance branch of the version they will ship
# in, never from main. main only ever receives release merges.
detect_base() {
    cur="$(git -C "$MAIN_REPO" symbolic-ref --quiet --short HEAD 2>/dev/null || true)"
    case "$cur" in
        advance/*) echo "$cur"; return ;;
    esac
    latest="$(git -C "$MAIN_REPO" for-each-ref --format='%(refname:short)' \
        'refs/remotes/origin/advance/*' | sed 's|^origin/||' | sort -V | tail -1)"
    if [ -n "$latest" ]; then echo "$latest"; else echo main; fi
}

# Prefer the remote-tracking ref so a new branch starts from what is actually
# published, not from a stale local copy.
resolve_ref() {
    ref="$1"
    if git -C "$MAIN_REPO" show-ref --verify --quiet "refs/remotes/origin/$ref"; then
        echo "origin/$ref"
    elif git -C "$MAIN_REPO" show-ref --verify --quiet "refs/heads/$ref"; then
        echo "$ref"
    else
        echo "$ref"   # a tag, SHA or explicit origin/... ref
    fi
}

# node_modules is gitignored, so tools/version-upgrade cannot run in a fresh
# worktree. Copy the main checkout's copy (offline, instant) or npm install.
seed_node_modules() {
    wt="$1"
    dst="$wt/tools/version-upgrade/node_modules"
    src="$MAIN_REPO/tools/version-upgrade/node_modules"
    [ -d "$dst" ] && return 0
    if [ -d "$src" ] && [ "$wt" != "$MAIN_REPO" ]; then
        cp -a "$src" "$dst"
        echo "Copied tools/version-upgrade/node_modules from the main checkout."
    elif command -v npm >/dev/null 2>&1; then
        echo "Installing tools/version-upgrade dependencies..."
        (cd "$wt/tools/version-upgrade" && npm install --silent)
    else
        echo "WARNING: no node_modules and no npm; tools/version-upgrade will not run." >&2
    fi
}

setup_worktree() {
    wt="$1"
    seed_node_modules "$wt"
    echo ""
    echo "Worktree ready at $wt"
    echo "  branch: $(git -C "$wt" symbolic-ref --quiet --short HEAD 2>/dev/null || echo detached)"
    echo ""
    echo "  cd $wt && dotnet build LSCore.sln"
}

case "${1:-}" in
    ""|-h|--help) usage ;;
    --here)
        setup_worktree "$MAIN_REPO"
        exit 0
        ;;
    -*) usage ;;
esac

BRANCH="$1"; shift
BASE=""
WT=""
FETCH=1

while [ $# -gt 0 ]; do
    case "$1" in
        --base) BASE="${2:?--base needs a ref}"; shift 2 ;;
        --path) WT="${2:?--path needs a directory}"; shift 2 ;;
        --no-fetch) FETCH=0; shift ;;
        *) usage ;;
    esac
done

if [ "$FETCH" -eq 1 ]; then
    git -C "$MAIN_REPO" fetch --quiet origin || \
        echo "WARNING: fetch failed; using the refs already on disk." >&2
fi

[ -n "$BASE" ] || BASE="$(detect_base)"
BASE_REF="$(resolve_ref "$BASE")"

# ../lscore-<topic>: a sibling of the main checkout, named for the branch tip.
if [ -z "$WT" ]; then
    topic="$(basename "$BRANCH" | tr -c 'A-Za-z0-9._-' '-' | sed 's/-*$//')"
    WT="$(dirname "$MAIN_REPO")/lscore-$topic"
fi

if [ -e "$WT" ]; then
    echo "ERROR: $WT already exists." >&2
    exit 1
fi

if git -C "$MAIN_REPO" show-ref --verify --quiet "refs/heads/$BRANCH"; then
    echo "Checking out existing local branch $BRANCH."
    git -C "$MAIN_REPO" worktree add "$WT" "$BRANCH"
elif git -C "$MAIN_REPO" show-ref --verify --quiet "refs/remotes/origin/$BRANCH"; then
    echo "Tracking origin/$BRANCH."
    git -C "$MAIN_REPO" worktree add --track -b "$BRANCH" "$WT" "origin/$BRANCH"
else
    echo "Creating $BRANCH from $BASE_REF."
    # --no-track: a new branch must not inherit the base's upstream, or a bare
    # 'git push' from the worktree would target the advance branch itself.
    git -C "$MAIN_REPO" worktree add --no-track -b "$BRANCH" "$WT" "$BASE_REF"
fi

WT="$(cd "$WT" && pwd)"
setup_worktree "$WT"
