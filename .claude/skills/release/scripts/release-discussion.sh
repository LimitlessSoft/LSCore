#!/usr/bin/env bash
# Creates the release discussion for a version, and the per-version label that groups it with the
# change discussions from that cycle. Prints the URL to put in the release notes.
#
#   bash .claude/skills/release/scripts/release-discussion.sh 10.0.1
#   bash .claude/skills/release/scripts/release-discussion.sh 10.0.1 --dry-run
#
# Why labels rather than a category per version: GitHub exposes no API for creating a discussion
# category — the GraphQL schema has createDiscussion, updateDiscussion and friends, but nothing for
# categories, and REST has no categories endpoint at all. Labels have createLabel and
# addLabelsToLabelable, and Discussion implements Labelable, so a per-version label gives the same
# grouping and is fully automatable. One host category is created by hand, once, ever.
#
# Idempotent: an existing label is reused, and an existing discussion with the same title is
# reused rather than duplicated, so re-running after a partial failure is safe.
set -uo pipefail

repo=${LSCORE_REPO:-LimitlessSoft/LSCore}
owner=${repo%/*}
name=${repo#*/}
category=${LSCORE_RELEASE_CATEGORY:-Releases}
label_color=${LSCORE_RELEASE_LABEL_COLOR:-0e8a16}

version=${1:-}
version=${version#advance/}
version=${version#v}
dry_run=0
[ "${2:-}" = "--dry-run" ] && dry_run=1

[ -n "$version" ] || { echo "usage: release-discussion.sh X.Y.Z [--dry-run]" >&2; exit 2; }

label="v$version"
title="v$version"
gq() { gh api graphql -f query="$1" "${@:2}"; }

# --- host category -------------------------------------------------------------------------------
read -r repo_id category_id < <(gq '
query($owner:String!,$name:String!){
  repository(owner:$owner,name:$name){
    id
    discussionCategories(first:100){nodes{id name}}
  }
}' -F owner="$owner" -F name="$name" \
  -q "[.data.repository.id, (.data.repository.discussionCategories.nodes[] | select(.name==\"$category\") | .id)] | join(\" \")" 2>/dev/null)

if [ -z "${repo_id:-}" ]; then
  echo "  FAIL could not read $repo over the API — is gh logged in?" >&2
  exit 2
fi
if [ -z "${category_id:-}" ]; then
  cat >&2 <<MSG
  FAIL discussions category '$category' does not exist — it is the one manual, one-time step
       create it: https://github.com/$repo/discussions/categories  ->  New category
                  name: $category
       (or point this at an existing one: LSCORE_RELEASE_CATEGORY='General')
MSG
  exit 1
fi

# --- per-version label ---------------------------------------------------------------------------
# REST for creation: createLabel has historically sat behind a preview header, REST never has.
if gh api "repos/$repo/labels/$label" >/dev/null 2>&1; then
  label_state="reused"
else
  if [ "$dry_run" -eq 1 ]; then
    label_state="would create"
  else
    gh api -X POST "repos/$repo/labels" -f name="$label" -f color="$label_color" \
      -f description="Release $label" >/dev/null 2>&1 \
      && label_state="created" || { echo "  FAIL could not create label '$label'" >&2; exit 1; }
  fi
fi

label_id=$(gq '
query($owner:String!,$name:String!,$label:String!){
  repository(owner:$owner,name:$name){ label(name:$label){ id } }
}' -F owner="$owner" -F name="$name" -F label="$label" -q '.data.repository.label.id' 2>/dev/null)

# --- the discussion ------------------------------------------------------------------------------
existing=$(gq '
query($owner:String!,$name:String!){
  repository(owner:$owner,name:$name){
    discussions(first:100,orderBy:{field:CREATED_AT,direction:DESC}){nodes{id title url}}
  }
}' -F owner="$owner" -F name="$name" \
  -q "[.data.repository.discussions.nodes[] | select(.title==\"$title\") | \"\(.id) \(.url)\"] | first // empty" 2>/dev/null)

body="Release notes and discussion for [$title](https://github.com/$repo/releases/tag/$title).

Packages for this release are on [NuGet](https://www.nuget.org/profiles/LimitlessSoft).
Everything discussed during this cycle is labelled [\`$label\`](https://github.com/$repo/discussions?discussions_q=label%3A%22$label%22)."

if [ -n "$existing" ]; then
  discussion_id=${existing%% *}
  discussion_url=${existing#* }
  echo "  ok   discussion '$title' already exists — reused"
elif [ "$dry_run" -eq 1 ]; then
  echo "  dry  would create discussion '$title' in '$category' (label: $label_state)"
  echo "       https://github.com/$repo/discussions?discussions_q=label%3A%22$label%22"
  exit 0
else
  read -r discussion_id discussion_url < <(gq '
  mutation($repo:ID!,$category:ID!,$title:String!,$body:String!){
    createDiscussion(input:{repositoryId:$repo,categoryId:$category,title:$title,body:$body}){
      discussion{ id url }
    }
  }' -F repo="$repo_id" -F category="$category_id" -F title="$title" -F body="$body" \
    -q '[.data.createDiscussion.discussion.id, .data.createDiscussion.discussion.url] | join(" ")' 2>/dev/null)
  [ -n "${discussion_id:-}" ] || { echo "  FAIL could not create the discussion" >&2; exit 1; }
  echo "  ok   discussion '$title' created ($label_state label '$label')"
fi

# --- label the discussion ------------------------------------------------------------------------
if [ "$dry_run" -eq 1 ]; then
  echo "  dry  would ensure label '$label' is applied"
elif [ -n "${label_id:-}" ] && [ -n "${discussion_id:-}" ]; then
  gq '
  mutation($labelable:ID!,$labels:[ID!]!){
    addLabelsToLabelable(input:{labelableId:$labelable,labelIds:$labels}){ clientMutationId }
  }' -F labelable="$discussion_id" -F labels="$label_id" >/dev/null 2>&1 \
    && echo "  ok   labelled '$label'" \
    || echo "  warn could not apply label '$label' — apply it by hand"
fi

echo "       discussion:   $discussion_url"
echo "       release link: https://github.com/$repo/discussions?discussions_q=label%3A%22$label%22"
