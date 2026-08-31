#!/usr/bin/env bash
# Checks that the Discussions category for a release version exists.
#
# Each version gets its own category (`v10.0.1` -> slug `v10-0-1`), nested under the **Releases**
# section in the Discussions sidebar. It holds that cycle's `vX.Y.Z - preview`, the individual
# change discussions, and the final `vX.Y.Z` announcement, and the release notes link to it.
#
# This one step cannot be automated, in either half:
#   * categories       — GraphQL has createDiscussion/updateDiscussion but no category mutation,
#                        and REST has no discussions/categories endpoint at all;
#   * the Releases section — the API has no notion of category groups. DiscussionCategory exposes
#                        no group field and the schema has no such type. It is UI-only.
# So the category is created by hand and dragged into the section. What is automated is never
# forgetting it, and everything that happens afterwards (see release-discussion.sh).
#
#   bash .claude/skills/release/scripts/check-discussions-category.sh 10.0.1
#   bash .claude/skills/release/scripts/check-discussions-category.sh advance/10.0.1
#
# Exits 0 if the category exists, 1 if missing, 2 if it could not be determined (no gh, not logged
# in, no network) — callers should treat 2 as a warning, not a failure.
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
echo "       the release notes link to it, and the cycle's discussions live in it"
echo "       create it: https://github.com/$repo/discussions/categories  ->  New category"
echo "                  name: v$version   (slug becomes $slug), then drag it under 'Releases'"
exit 1
