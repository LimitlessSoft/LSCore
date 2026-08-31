#!/usr/bin/env bash
# Pre-release checks for LSCore. Run from the repo root.
#
# The version being released comes from the advance branch name. `advance/*` is protected, so the
# bump is committed on a branch cut from it rather than on it directly. Pass that advance branch
# as the first argument when the checkout is not on it:
#
#   bash .claude/skills/release/scripts/preflight.sh advance/10.0.1
set -uo pipefail
cd "$(git rev-parse --show-toplevel)" || exit 1

fail=0
ok()   { printf '  ok   %s\n' "$1"; }
bad()  { printf '  FAIL %s\n' "$1"; fail=1; }
warn() { printf '  warn %s\n' "$1"; }

echo "LSCore release preflight"
echo

checked_out=$(git rev-parse --abbrev-ref HEAD)
branch=${1:-$checked_out}
case "$branch" in
  advance/*)
    if [ "$branch" = "$checked_out" ]; then
      ok "on $branch"
    else
      ok "releasing $branch, from $checked_out"
    fi
    ;;
  *) bad "'$branch' is not an advance/* branch  (pass one as the first argument, e.g. advance/10.0.1)" ;;
esac

if [ -z "$(git status --porcelain)" ]; then
  ok "working tree clean"
else
  bad "working tree dirty — version-upgrade.sh runs 'git add ../../.' and would sweep these in:"
  git status --short | sed 's/^/       /'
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
