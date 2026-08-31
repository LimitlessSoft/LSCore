#!/usr/bin/env bash
# Posts a cycle's discussion and tags it with that version's label. Prints the URL for the notes.
#
#   bash .claude/skills/release/scripts/release-discussion.sh 10.0.1 --preview   # cycle opens
#   bash .claude/skills/release/scripts/release-discussion.sh 10.0.1             # at release
#   bash .claude/skills/release/scripts/release-discussion.sh 10.0.1 --dry-run   # writes nothing
#
# Grouping is by label, not by a category per version, for two reasons:
#   * a repository may have at most 25 discussion categories, so one per release has a ceiling —
#     9.1.3 through 10.0.0 already spent four of them;
#   * categories cannot be created through the API at all. GraphQL exposes eight discussion
#     mutations and none for categories, REST has no discussions/categories endpoint, and the
#     Releases sidebar section is UI-only — DiscussionCategory has no group field and no such type
#     exists in the schema. Labels have createLabel and addLabelsToLabelable, and Discussion
#     implements Labelable, so labels give the same per-cycle view and need no manual step.
#
# Idempotent: an existing label or discussion is reused, never duplicated.
set -uo pipefail

repo=${LSCORE_REPO:-LimitlessSoft/LSCore}
owner=${repo%/*}
name=${repo#*/}
label_color=${LSCORE_RELEASE_LABEL_COLOR:-0e8a16}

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

label="v$version"
filter="https://github.com/$repo/discussions?discussions_q=label%3A%22$label%22"

if [ "$preview" -eq 1 ]; then
  title="v$version - preview"
  body="Work in progress for v$version. Anything intended for this release belongs here, or in its own
discussion labelled [\`$label\`]($filter)."
else
  title="v$version"
  body="v$version is released.

- [Release notes](https://github.com/$repo/releases/tag/v$version)
- [Packages on NuGet](https://www.nuget.org/profiles/LimitlessSoft)

Everything from this cycle is labelled [\`$label\`]($filter)."
fi

# Past cycles were inconsistent about case ("v9.1.4 - preview" vs "v9.1.5 - Preview"), so reuse
# matches case-insensitively rather than posting a near-duplicate.
title_lc=$(printf '%s' "$title" | tr '[:upper:]' '[:lower:]')

gq() { gh api graphql -f query="$1" "${@:2}"; }

# --- host category ---------------------------------------------------------------------------
# Prefer a category named by LSCORE_RELEASE_CATEGORY, then "Releases" if one is ever made, then
# "General". Falling back keeps a release from ever being blocked on a manual step.
categories=$(gq '
query($owner:String!,$name:String!){
  repository(owner:$owner,name:$name){
    id
    discussionCategories(first:100){nodes{id name}}
  }
}' -F owner="$owner" -F name="$name" \
  -q '[.data.repository.id] + [.data.repository.discussionCategories.nodes[] | "\(.id)\t\(.name)"] | join("\n")' 2>/dev/null)

repo_id=$(head -1 <<<"$categories")
[ -n "$repo_id" ] || { echo "  FAIL could not read $repo over the API — is gh logged in?" >&2; exit 2; }

category_id=""; category_name=""
for want in ${LSCORE_RELEASE_CATEGORY:+"$LSCORE_RELEASE_CATEGORY"} "Releases" "General"; do
  line=$(awk -F'\t' -v w="$want" 'NR>1 && $2==w {print; exit}' <<<"$categories")
  if [ -n "$line" ]; then
    category_id=${line%%$'\t'*}; category_name=${line#*$'\t'}; break
  fi
done
[ -n "$category_id" ] || { echo "  FAIL no usable discussions category found in $repo" >&2; exit 1; }

# --- per-version label -------------------------------------------------------------------------
# REST for creation: createLabel has historically sat behind a preview header, REST never has.
if gh api "repos/$repo/labels/$label" >/dev/null 2>&1; then
  label_state="reused"
elif [ "$dry_run" -eq 1 ]; then
  label_state="would be created"
else
  gh api -X POST "repos/$repo/labels" -f name="$label" -f color="$label_color" \
    -f description="Release $label" >/dev/null 2>&1 \
    && label_state="created" || { echo "  FAIL could not create label '$label'" >&2; exit 1; }
fi
echo "  ok   label '$label' $label_state"

label_id=$(gq '
query($owner:String!,$name:String!,$label:String!){
  repository(owner:$owner,name:$name){ label(name:$label){ id } }
}' -F owner="$owner" -F name="$name" -F label="$label" -q '.data.repository.label.id' 2>/dev/null)

# --- the discussion ----------------------------------------------------------------------------
existing=$(gq '
query($owner:String!,$name:String!){
  repository(owner:$owner,name:$name){
    discussions(first:100,orderBy:{field:CREATED_AT,direction:DESC}){nodes{id title url}}
  }
}' -F owner="$owner" -F name="$name" \
  -q "[.data.repository.discussions.nodes[] | select((.title|ascii_downcase)==\"$title_lc\") | \"\(.id)\t\(.url)\"] | first // empty" 2>/dev/null)

discussion_id=""; discussion_url=""
if [ -n "$existing" ]; then
  discussion_id=${existing%%$'\t'*}; discussion_url=${existing#*$'\t'}
  echo "  ok   '$title' already exists — reused"
elif [ "$dry_run" -eq 1 ]; then
  echo "  dry  would create '$title' in '$category_name'"
else
  read -r discussion_id discussion_url < <(gq '
  mutation($repo:ID!,$category:ID!,$title:String!,$body:String!){
    createDiscussion(input:{repositoryId:$repo,categoryId:$category,title:$title,body:$body}){
      discussion{ id url }
    }
  }' -F repo="$repo_id" -F category="$category_id" -F title="$title" -F body="$body" \
    -q '[.data.createDiscussion.discussion.id, .data.createDiscussion.discussion.url] | join(" ")' 2>/dev/null)
  [ -n "${discussion_id:-}" ] || { echo "  FAIL could not create '$title'" >&2; exit 1; }
  echo "  ok   created '$title' in '$category_name'"
fi

# --- label the discussion ----------------------------------------------------------------------
if [ "$dry_run" -eq 1 ]; then
  echo "  dry  would ensure '$label' is applied"
elif [ -n "$label_id" ] && [ -n "$discussion_id" ]; then
  gq '
  mutation($labelable:ID!,$labels:[ID!]!){
    addLabelsToLabelable(input:{labelableId:$labelable,labelIds:$labels}){ clientMutationId }
  }' -F labelable="$discussion_id" -F labels="$label_id" >/dev/null 2>&1 \
    && echo "  ok   labelled '$label'" \
    || echo "  warn could not apply '$label' — apply it by hand"
fi

[ -n "$discussion_url" ] && echo "       discussion:   $discussion_url"
echo "       release link: $filter"
