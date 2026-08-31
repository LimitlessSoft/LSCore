#!/usr/bin/env bash
# Posts a cycle's discussion into that version's category — the part of the convention that IS
# automatable. The category itself is made by hand (see check-discussions-category.sh for why).
#
#   bash .claude/skills/release/scripts/release-discussion.sh 10.0.1 --preview   # cycle opens
#   bash .claude/skills/release/scripts/release-discussion.sh 10.0.1             # at release
#   bash .claude/skills/release/scripts/release-discussion.sh 10.0.1 --dry-run
#
# Matches what 9.1.3 and 9.1.4 did by hand: a "vX.Y.Z - preview" thread when the advance branch
# opens, and a "vX.Y.Z" announcement at release. Change discussions are written by people during
# the cycle and keep using the existing workflow labels (accepted, implemented, on hold, ...).
#
# Idempotent: an existing discussion with the same title in that category is reused, never
# duplicated, so re-running after a partial failure is safe.
set -uo pipefail

repo=${LSCORE_REPO:-LimitlessSoft/LSCore}
owner=${repo%/*}
name=${repo#*/}

version=""; preview=0; dry_run=0
for arg in "$@"; do
  case "$arg" in
    --preview) preview=1 ;;
    --dry-run) dry_run=1 ;;
    *) version=$arg ;;
  esac
done
version=${version#advance/}; version=${version#v}
[ -n "$version" ] || { echo "usage: release-discussion.sh X.Y.Z [--preview] [--dry-run]" >&2; exit 2; }

slug="v${version//./-}"
if [ "$preview" -eq 1 ]; then
  title="v$version - preview"
  body="Work in progress for v$version. Post anything intended for this release here, and it will be
collected under [v$version](https://github.com/$repo/discussions/categories/$slug)."
else
  title="v$version"
  body="v$version is released.

- [Release notes](https://github.com/$repo/releases/tag/v$version)
- [Packages on NuGet](https://www.nuget.org/profiles/LimitlessSoft)

Everything discussed during this cycle is in the
[v$version](https://github.com/$repo/discussions/categories/$slug) category."
fi

# Past cycles were inconsistent about case ("v9.1.4 - preview" vs "v9.1.5 - Preview"), so reuse
# matches case-insensitively rather than posting a near-duplicate.
title_lc=$(printf '%s' "$title" | tr '[:upper:]' '[:lower:]')

gq() { gh api graphql -f query="$1" "${@:2}"; }

read -r repo_id category_id < <(gq '
query($owner:String!,$name:String!){
  repository(owner:$owner,name:$name){
    id
    discussionCategories(first:100){nodes{id slug}}
  }
}' -F owner="$owner" -F name="$name" \
  -q "[.data.repository.id, (.data.repository.discussionCategories.nodes[] | select(.slug==\"$slug\") | .id)] | join(\" \")" 2>/dev/null)

[ -n "${repo_id:-}" ] || { echo "  FAIL could not read $repo over the API — is gh logged in?" >&2; exit 2; }
if [ -z "${category_id:-}" ]; then
  echo "  FAIL discussions category '$slug' does not exist — create it first:" >&2
  echo "       bash .claude/skills/release/scripts/check-discussions-category.sh $version" >&2
  exit 1
fi

existing=$(gq '
query($owner:String!,$name:String!){
  repository(owner:$owner,name:$name){
    discussions(first:100,orderBy:{field:CREATED_AT,direction:DESC}){nodes{title url category{slug}}}
  }
}' -F owner="$owner" -F name="$name" \
  -q "[.data.repository.discussions.nodes[] | select(.category.slug==\"$slug\" and (.title|ascii_downcase)==\"$title_lc\") | .url] | first // empty" 2>/dev/null)

if [ -n "$existing" ]; then
  echo "  ok   '$title' already exists — reused"
  echo "       $existing"
elif [ "$dry_run" -eq 1 ]; then
  echo "  dry  would create '$title' in category '$slug'"
else
  url=$(gq '
  mutation($repo:ID!,$category:ID!,$title:String!,$body:String!){
    createDiscussion(input:{repositoryId:$repo,categoryId:$category,title:$title,body:$body}){
      discussion{ url }
    }
  }' -F repo="$repo_id" -F category="$category_id" -F title="$title" -F body="$body" \
    -q '.data.createDiscussion.discussion.url' 2>/dev/null)
  [ -n "$url" ] || { echo "  FAIL could not create '$title'" >&2; exit 1; }
  echo "  ok   created '$title'"
  echo "       $url"
fi

echo "       release notes link: https://github.com/$repo/discussions/categories/$slug"
