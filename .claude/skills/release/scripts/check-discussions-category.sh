#!/usr/bin/env bash
# Checks that the Discussions category for a release version exists.
#
# Release notes link to https://github.com/LimitlessSoft/LSCore/discussions/categories/vX-Y-Z, and
# the cycle's "preview" and per-change discussions live in that category too. GitHub exposes no API
# for creating a category — only discussions — so this cannot be automated away; it prints the exact
# thing to click instead. Run it when the advance branch opens, so the category is there for the
# whole cycle rather than discovered missing at release time.
#
#   bash .claude/skills/release/scripts/check-discussions-category.sh 10.0.1
#   bash .claude/skills/release/scripts/check-discussions-category.sh advance/10.0.1
#
# Exits 0 if the category exists, 1 if it is missing, 2 if the answer could not be determined
# (no gh, not logged in, no network) — callers should treat 2 as a warning, not a failure.
set -uo pipefail

repo=${LSCORE_REPO:-LimitlessSoft/LSCore}
owner=${repo%/*}
name=${repo#*/}

version=${1:-}
version=${version#advance/}
version=${version#v}
if [ -z "$version" ]; then
  echo "  FAIL no version given (e.g. 10.0.1, or advance/10.0.1)"
  exit 2
fi

slug="v${version//./-}"

command -v gh >/dev/null 2>&1 || { echo "  warn gh not installed — cannot check the '$slug' discussions category"; exit 2; }

categories=$(gh api graphql -f query="
{
  repository(owner: \"$owner\", name: \"$name\") {
    discussionCategories(first: 100) { nodes { slug } }
  }
}" -q '.data.repository.discussionCategories.nodes[].slug' 2>/dev/null)

if [ -z "$categories" ]; then
  echo "  warn could not read discussion categories for $repo — check '$slug' by hand"
  exit 2
fi

if grep -qxF "$slug" <<<"$categories"; then
  echo "  ok   discussions category '$slug' exists"
  exit 0
fi

echo "  FAIL discussions category '$slug' does not exist"
echo "       release notes link to it and the cycle's preview discussion lives in it"
echo "       create it: https://github.com/$repo/discussions/categories  ->  New category"
echo "                  name: v$version    (slug becomes $slug)"
exit 1
