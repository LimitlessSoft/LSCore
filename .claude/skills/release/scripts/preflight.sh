#!/usr/bin/env bash
# Pre-release checks for LSCore. Run from the repo root.
#
# The version being released comes from the advance branch name. The script starts by putting the
# checkout on that branch and pulling it to the latest commit, so every check below runs against
# what is actually published rather than a stale local copy. Pass the branch when the checkout is
# not already on it:
#
#   bash .claude/skills/release/scripts/preflight.sh advance/10.0.1
set -uo pipefail
cd "$(git rev-parse --show-toplevel)" || exit 1

fail=0
ok()   { printf '  ok   %s\n' "$1"; }
bad()  { printf '  FAIL %s\n' "$1"; fail=1; }
warn() { printf '  warn %s\n' "$1"; }
die()  { printf '  FAIL %s\n' "$1"; echo; echo "Preflight FAILED — resolve the above before bumping."; exit 1; }

echo "LSCore release preflight"
echo

checked_out=$(git rev-parse --abbrev-ref HEAD)
branch=${1:-$checked_out}
case "$branch" in
  advance/*) ;;
  *) die "'$branch' is not an advance/* branch  (pass one as the first argument, e.g. advance/10.0.1)" ;;
esac

# Switch to the advance branch and fast-forward it first — the version, the workflow and the build
# are all checked against that branch's latest commit, not against whatever happened to be here.
if [ -n "$(git status --porcelain)" ]; then
  bad "working tree dirty — cannot switch to $branch, and version-upgrade.sh runs 'git add ../../.'"
  git status --short | sed 's/^/       /'
  echo
  echo "Preflight FAILED — resolve the above before bumping."
  exit 1
fi
ok "working tree clean"

git fetch --quiet origin || warn "fetch failed; using the refs already on disk"

if [ "$branch" != "$checked_out" ]; then
  # A branch checked out in another worktree cannot be checked out here.
  other=$(git worktree list --porcelain | awk -v b="refs/heads/$branch" '
    /^worktree /{ wt = substr($0, 10) }
    $0 == "branch " b { print wt }' | grep -vFx "$PWD")
  [ -n "$other" ] && die "$branch is checked out in another worktree ($other) — run preflight from there"

  if git show-ref --verify --quiet "refs/heads/$branch"; then
    git checkout --quiet "$branch" || die "could not check out $branch"
  elif git show-ref --verify --quiet "refs/remotes/origin/$branch"; then
    git checkout --quiet --track "origin/$branch" || die "could not check out origin/$branch"
  else
    die "$branch exists neither locally nor on origin"
  fi
  ok "switched to $branch (from $checked_out)"
else
  ok "on $branch"
fi

if git rev-parse --quiet --verify "refs/remotes/origin/$branch" >/dev/null; then
  if git merge-base --is-ancestor HEAD "origin/$branch"; then
    git merge --quiet --ff-only "origin/$branch" || die "could not fast-forward $branch to origin/$branch"
    ok "pulled to $(git rev-parse --short HEAD) — up to date with origin/$branch"
  else
    bad "$branch has local commits not on origin/$branch — push or reset before releasing"
    git log --oneline "origin/$branch..HEAD" | sed 's/^/       /'
  fi
else
  warn "$branch has no origin counterpart — nothing to pull"
fi

config_version=$(sed -n 's/.*"currentVersion":"\([^"]*\)".*/\1/p' tools/version-upgrade/version-upgrade.config)
ok "last released version (config): ${config_version:-UNKNOWN}"

branch_version=${branch#advance/}
IFS=. read -r maj min pat <<<"$config_version"
if [ -n "${pat:-}" ]; then
  echo "       next patch: $maj.$min.$((pat + 1))   next minor: $maj.$((min + 1)).0"
  if [ "$branch_version" != "$maj.$min.$((pat + 1))" ] && [ "$branch_version" != "$maj.$((min + 1)).0" ]; then
    warn "branch targets $branch_version, which is neither — a major bump needs manual steps (see SKILL.md)"
  fi
fi

# The release notes link to the vX-Y-Z discussions category, and the cycle's preview and per-change
# discussions live there. It cannot be created via API, so catch a missing one here rather than
# after the tag is pushed. Ideally it already exists — the branch-open step checks it too.
check_discussions=$(dirname "$0")/check-discussions-category.sh
if [ -f "$check_discussions" ]; then
  discussions_out=$(bash "$check_discussions" "$branch_version")
  case $? in
    0) printf '%s\n' "$discussions_out" ;;
    1) printf '%s\n' "$discussions_out"; fail=1 ;;
    *) printf '%s\n' "$discussions_out" ;;
  esac
else
  warn "check-discussions-category.sh missing — vX-Y-Z category unverified"
fi

# Publishable projects and workflow jobs must stay 1:1, or a package silently never ships.
wf=.github/workflows/pack-and-publish-nuget.yml
missing=0
while IFS= read -r p; do
  grep -q "dotnet pack $p " "$wf" || { bad "no publish job for $p"; missing=1; }
done < <(grep -l "<Description>" $(find src -name '*.csproj') | sort)
while IFS= read -r p; do
  [ -f "$p" ] || { bad "workflow packs missing project $p"; missing=1; continue; }
  grep -q "<Description>" "$p" || { bad "workflow packs $p but it has no <Description>"; missing=1; }
done < <(grep -oP '(?<=dotnet pack )\S+\.csproj' "$wf" | sort)
[ "$missing" -eq 0 ] && ok "$(grep -c 'dotnet pack' "$wf") publish jobs match $(grep -l '<Description>' $(find src -name '*.csproj') | wc -l) publishable projects"

if dotnet build LSCore.sln --nologo -v q >/tmp/lscore-preflight-build.log 2>&1; then
  ok "solution builds"
else
  bad "solution build failed — see /tmp/lscore-preflight-build.log"
  tail -5 /tmp/lscore-preflight-build.log | sed 's/^/       /'
fi

echo
[ "$fail" -eq 0 ] && echo "Preflight passed." || echo "Preflight FAILED — resolve the above before bumping."
exit "$fail"
