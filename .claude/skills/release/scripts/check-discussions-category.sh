#!/usr/bin/env bash
# Checks that the host Discussions category exists — the one manual prerequisite of the release
# discussion automation.
#
# Release discussions are created by release-discussion.sh into a single permanent category and
# grouped per version by a label. GitHub exposes no API for creating a category (createDiscussion
# exists, nothing for categories, and REST has no categories endpoint), so that one category is
# made by hand, once. Everything after it is automated.
#
#   bash .claude/skills/release/scripts/check-discussions-category.sh
#   LSCORE_RELEASE_CATEGORY=General bash .claude/skills/release/scripts/check-discussions-category.sh
#
# Exits 0 if it exists, 1 if missing, 2 if it could not be determined (no gh, not logged in, no
# network) — callers should treat 2 as a warning, not a failure.
set -uo pipefail

repo=${LSCORE_REPO:-LimitlessSoft/LSCore}
owner=${repo%/*}
name=${repo#*/}
category=${LSCORE_RELEASE_CATEGORY:-Releases}

command -v gh >/dev/null 2>&1 || { echo "  warn gh not installed — cannot check the '$category' discussions category"; exit 2; }

categories=$(gh api graphql -f query="
{
  repository(owner: \"$owner\", name: \"$name\") {
    discussionCategories(first: 100) { nodes { name } }
  }
}" -q '.data.repository.discussionCategories.nodes[].name' 2>/dev/null)

if [ -z "$categories" ]; then
  echo "  warn could not read discussion categories for $repo — check '$category' by hand"
  exit 2
fi

if grep -qxF "$category" <<<"$categories"; then
  echo "  ok   discussions category '$category' exists"
  exit 0
fi

echo "  FAIL discussions category '$category' does not exist"
echo "       release-discussion.sh posts every release discussion into it"
echo "       create it: https://github.com/$repo/discussions/categories  ->  New category"
echo "                  name: $category"
echo "       (or point the release scripts at an existing one: LSCORE_RELEASE_CATEGORY='General')"
exit 1
