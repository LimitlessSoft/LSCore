#!/usr/bin/env bash
# Builds the release notes for a version from the pull requests merged since the previous release,
# and writes them to the GitHub release and the release discussion.
#
#   bash .claude/skills/release/scripts/release-notes.sh 10.0.1            # print them
#   bash .claude/skills/release/scripts/release-notes.sh 10.0.1 --apply    # write both
#
# A release used to ship with notes consisting of a single "Release logs" link, which said nothing
# about what changed. Every merged PR title is already a serviceable one-line description, so the
# notes are assembled from those rather than written by hand.
#
# Grouping is decided per PR, in this order:
#   1. an "internal" label on the PR forces it into Internal;
#   2. a branch named for test, CI, skill or release plumbing is Internal;
#   3. otherwise it is consumer-facing only if it touched a publishable project (src/LSCore*) --
#      changes confined to src/SampleApps, tests/ or .github/ are Internal.
# Neither signal is sufficient alone: the .NET 10 upgrade touched only csprojs, while the CI PR
# touched nine .cs files under src/LSCore*. The version bump and the release merge are dropped.
set -uo pipefail

repo=${LSCORE_REPO:-LimitlessSoft/LSCore}
version=""; apply=0
for arg in "$@"; do
  case "$arg" in
    --apply) apply=1 ;;
    *) version=$arg ;;
  esac
done
version=${version#advance/}; version=${version#v}
[ -n "$version" ] || { echo "usage: release-notes.sh X.Y.Z [--apply]" >&2; exit 2; }
tag="v$version"

# Range: previous release tag .. this one. Before tagging, measure to HEAD instead so the notes can
# be previewed while preparing the release.
all_tags=$(git tag -l 'v*' | sort -V)
if grep -qFx "$tag" <<<"$all_tags"; then
  prev=$(grep -B1 -Fx "$tag" <<<"$all_tags" | head -1)
  [ "$prev" = "$tag" ] && prev=""          # the very first release has no predecessor
else
  prev=$(tail -1 <<<"$all_tags")           # not tagged yet: measure from the latest release
fi
if git rev-parse -q --verify "refs/tags/$tag" >/dev/null; then end=$tag; else end=HEAD; fi
range=${prev:+$prev..}$end

titles=$(mktemp); trap 'rm -f "$titles"' EXIT
gh pr list --repo "$repo" --state merged --limit 300 \
  --json number,title,headRefName,labels \
  -q '.[] | "\(.number)\t\(.headRefName)\t\([.labels[].name]|join(","))\t\(.title)"' > "$titles" 2>/dev/null

fixes=""; features=""; internal=""
while read -r sha subject; do
  num=$(sed -n 's/.*Merge pull request #\([0-9]\+\).*/\1/p' <<<"$subject")
  [ -n "$num" ] || continue

  row=$(grep -P "^$num\t" "$titles" | head -1)
  if [ -n "$row" ]; then
    head_ref=$(cut -f2 <<<"$row"); labels=$(cut -f3 <<<"$row"); title=$(cut -f4 <<<"$row")
  else
    head_ref=$(sed -n 's/.*from [^/]*\/\(.*\)/\1/p' <<<"$subject"); labels=""; title=$head_ref
  fi

  # The release merge and the bump are mechanics, not changes.
  case "$head_ref" in
    advance/*|feature/version-bump-*) continue ;;
  esac

  entry="$num"$'\t'"- $title ([#$num](https://github.com/$repo/pull/$num))"

  is_internal=0
  [[ ",$labels," == *",internal,"* ]] && is_internal=1
  case "$head_ref" in
    feature/test-*|feature/tests-*|feature/ci-*|feature/release-*|feature/advance-*|*skill*) is_internal=1 ;;
  esac
  # Only a change to a publishable project can reach consumers; SampleApps and tests cannot.
  git diff --name-only "$sha^1" "$sha" -- 'src/LSCore*' 2>/dev/null | grep -q . || is_internal=1

  if [ "$is_internal" -eq 1 ]; then
    internal+="$entry"$'\n'
  elif [[ "$head_ref" == bugfix/* ]]; then
    fixes+="$entry"$'\n'
  else
    features+="$entry"$'\n'
  fi
done < <(git log "$range" --merges --format='%H %s')

# Merge order is jumbled relative to PR number; sort each group so it reads in the order the work
# was raised.
sortg() { [ -n "$1" ] && printf '%s' "$1" | grep . | sort -n | cut -f2-; }
if [ "${from_commits:-0}" -eq 0 ]; then
  features=$(sortg "$features"); fixes=$(sortg "$fixes"); internal=$(sortg "$internal")
fi

# Releases before the pull-request workflow have no merge commits to read, and an empty
# "What's changed" would assert that nothing changed. Fall back to the commit subjects, which are
# descriptive enough ("Validator resolved as Singleton", "Write exception message to response body").
if [ -z "$features$fixes$internal" ]; then
  while read -r sha subject; do
    case "$subject" in
      "Version upgrade to "*|"Merge "*) continue ;;
    esac
    entry="- $subject ([\`${sha:0:7}\`](https://github.com/$repo/commit/$sha))"
    if git diff --name-only "$sha^" "$sha" -- 'src/LSCore*' 2>/dev/null | grep -q .; then
      features+="$entry"$'\n'
    else
      internal+="$entry"$'\n'
    fi
  done < <(git log "$range" --no-merges --format='%H %s')
  from_commits=1
fi

notes="## What's changed"$'\n'
head_first="Features"
[ "${from_commits:-0}" -eq 1 ] && head_first="Changes"
[ -n "$features" ] && notes+=$'\n'"### $head_first"$'\n'"$features"$'\n'
[ -n "$fixes" ]    && notes+=$'\n'"### Fixes"$'\n'"$fixes"$'\n'
[ -n "$internal" ] && notes+=$'\n'"### Internal"$'\n'"$internal"$'\n'
# Only link the label view when that label actually exists, or older releases get a link to an
# empty search.
footer=""
if gh api "repos/$repo/labels/$tag" >/dev/null 2>&1; then
  footer="[Release logs](https://github.com/$repo/discussions?discussions_q=label%3A%22$tag%22)"
fi
if [ -n "$prev" ]; then
  [ -n "$footer" ] && footer+=" · "
  footer+="[Full changelog](https://github.com/$repo/compare/$prev...$tag)"
fi
[ -n "$footer" ] && notes+=$'\n'"$footer"

n_f=$(grep -c . <<<"$features"); n_x=$(grep -c . <<<"$fixes"); n_i=$(grep -c . <<<"$internal")
echo "  ok   $range — ${n_f} $(tr 'A-Z' 'a-z' <<<"$head_first"), ${n_x} fixes, ${n_i} internal" >&2

if [ "$apply" -eq 0 ]; then
  printf '%s\n' "$notes"
  echo >&2
  echo "  dry run — re-run with --apply to write the release and the discussion" >&2
  exit 0
fi

if gh release view "$tag" --repo "$repo" >/dev/null 2>&1; then
  printf '%s\n' "$notes" | gh release edit "$tag" --repo "$repo" --notes-file - >/dev/null \
    && echo "  ok   release $tag notes updated" >&2
else
  echo "  warn release $tag does not exist yet — create it first" >&2
fi

owner=${repo%/*}; name=${repo#*/}
read -r did existing_body < <(gh api graphql -f query='
query($owner:String!,$name:String!){
  repository(owner:$owner,name:$name){
    discussions(first:100,orderBy:{field:CREATED_AT,direction:DESC}){nodes{id title body}}
  }
}' -F owner="$owner" -F name="$name" \
  -q "[.data.repository.discussions.nodes[] | select((.title|ascii_downcase)==\"${tag,,}\") | \"\(.id) \(.body | gsub(\"\\n\"; \" \"))\"] | first // empty" 2>/dev/null)

# Older releases have hand-written discussion bodies -- \"Post release feedback discussion\" plus a
# curated list of what shipped. Only a body this tooling generated may be replaced.
if [ -n "${did:-}" ] && [ -n "${existing_body:-}" ] && [[ "$existing_body" != "$tag is released."* ]]; then
  echo "  warn discussion '$tag' has a hand-written body — left alone" >&2
  did=""; handwritten=1
fi

if [ -n "${did:-}" ]; then
  body="$tag is released."$'\n\n'"$notes"$'\n\n'"- [Packages on NuGet](https://www.nuget.org/profiles/LimitlessSoft)"
  gh api graphql -f query='
  mutation($id:ID!,$body:String!){ updateDiscussion(input:{discussionId:$id,body:$body}){ discussion{ url } } }' \
    -F id="$did" -F body="$body" -q '.data.updateDiscussion.discussion.url' >/dev/null 2>&1 \
    && echo "  ok   discussion '$tag' body updated" >&2 \
    || echo "  warn could not update the '$tag' discussion" >&2
elif [ "${handwritten:-0}" -eq 0 ]; then
  echo "  warn no '$tag' discussion found — run release-discussion.sh first" >&2
fi
