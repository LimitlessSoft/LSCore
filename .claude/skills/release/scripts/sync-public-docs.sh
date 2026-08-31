#!/usr/bin/env bash
# Sweeps the version and target-framework prose on the public docs site after a release.
#
#   bash .claude/skills/release/scripts/sync-public-docs.sh 10.0.1              # show the diff
#   bash .claude/skills/release/scripts/sync-public-docs.sh 10.0.1 --apply      # write it
#   bash .claude/skills/release/scripts/sync-public-docs.sh 10.0.1 --apply --push
#
# The public pages state the current version and target framework in prose -- "targets **.NET 10.0**
# (version 10.0.0 at time of writing)", "currently `10.0.0`", package tables, the SDK prerequisite
# link. Nothing enforces those, so they go stale silently: the site still advertised .NET 9 and
# 9.1.4.1 after 10.0.0 shipped.
#
# Only versions this repository has actually released are rewritten -- the list comes from its own
# `v*` tags. That is what keeps third-party versions on the same pages (FluentValidation 11.11.0,
# Newtonsoft.Json 13.0.3) from being swept up. Prose that deliberately names an older release can be
# protected with a marker:
#
#     <!-- version-sweep:ignore start -->
#     The 9.1.x line remains on NuGet and continues to target `net9.0`.
#     <!-- version-sweep:ignore end -->
set -uo pipefail

docs_remote=${LSCORE_DOCS_REMOTE:-git@github.com:LimitlessSoft/LSCore-docs.git}
version=""; apply=0; push=0; docs_dir=""
while [ $# -gt 0 ]; do
  case "$1" in
    --apply) apply=1 ;;
    --push)  push=1 ;;
    --repo)  shift; docs_dir=${1:-} ;;
    *)       version=$1 ;;
  esac
  shift
done
version=${version#advance/}; version=${version#v}
[ -n "$version" ] || { echo "usage: sync-public-docs.sh X.Y.Z [--apply] [--push] [--repo <path>]" >&2; exit 2; }
major=${version%%.*}

# Released versions, longest first so 9.1.4.1 is rewritten before 9.1.4 can match its prefix.
mapfile -t released < <(git tag -l 'v*' | sed 's/^v//' | grep -vFx "$version" \
                        | awk '{print length, $0}' | sort -rn | cut -d' ' -f2-)

if [ ${#released[@]} -eq 0 ]; then
  echo "  warn no released tags found — nothing to rewrite from" >&2
fi

cleanup=0
if [ -z "$docs_dir" ]; then
  docs_dir=$(mktemp -d)
  cleanup=1
  git clone -q "$docs_remote" "$docs_dir" || { echo "  FAIL could not clone $docs_remote" >&2; exit 1; }
fi
[ -d "$docs_dir/docs" ] || { echo "  FAIL $docs_dir/docs not found — is that the LSCore-docs repo?" >&2; exit 1; }

for f in "$docs_dir"/docs/*.md; do
  awk -v newv="$version" -v major="$major" -v olds="$(printf '%s,' "${released[@]}")" '
    BEGIN { n = split(olds, tmp, ","); for (i = 1; i <= n; i++) if (tmp[i] != "") known[tmp[i]] = 1 }

    # Replace a version token only when it is exactly a version this repo released. Matching whole
    # tokens rather than substrings is what leaves third-party versions on the same page alone
    # (FluentValidation 11.11.0, Newtonsoft.Json 13.0.3) and stops 9.0.1 eating 9.0.12.
    function sweep_versions(line,   out, tok) {
      out = ""
      while (match(line, /[0-9]+\.[0-9]+\.[0-9]+(\.[0-9]+)?/)) {
        tok = substr(line, RSTART, RLENGTH)
        out = out substr(line, 1, RSTART - 1) (tok in known ? newv : tok)
        line = substr(line, RSTART + RLENGTH)
      }
      return out line
    }

    /<!-- *version-sweep:ignore +start *-->/ { skip = 1 }
    /<!-- *version-sweep:ignore +end *-->/   { skip = 0 }
    {
      if (!skip) {
        $0 = sweep_versions($0)
        # Whole-match replacement: anchoring on the old major would let a v1 tag rewrite ".NET 10.0"
        # into ".NET 100.0", and again on every later run.
        gsub(/\.NET [0-9]+/, ".NET " major)
        gsub(/net[0-9]+\.0/, "net" major ".0")
        gsub(/dotnet\/[0-9]+\.0/, "dotnet/" major ".0")
      }
      print
    }
  ' "$f" > "$f.swept" && mv "$f.swept" "$f"
done

if ! git -C "$docs_dir" diff --quiet; then
  echo "  changes for $version:"
  git -C "$docs_dir" --no-pager diff --stat | sed 's/^/       /'
  git -C "$docs_dir" --no-pager diff -U0 | grep -E '^[+-][^+-]' | sed 's/^/       /'
else
  echo "  ok   public docs already state $version and .NET $major"
  [ "$cleanup" -eq 1 ] && rm -rf "$docs_dir"
  exit 0
fi

if [ "$apply" -eq 0 ]; then
  echo
  echo "  dry run — re-run with --apply to keep these edits"
  [ "$cleanup" -eq 1 ] && rm -rf "$docs_dir"
  exit 0
fi

git -C "$docs_dir" commit -aqm "Update docs for the $version release" || { echo "  FAIL commit failed" >&2; exit 1; }
echo "  ok   committed in $docs_dir"
if [ "$push" -eq 1 ]; then
  git -C "$docs_dir" push -q origin && echo "  ok   pushed — the site rebuilds from the default branch"
else
  echo "       not pushed; run with --push, or push from $docs_dir"
fi
[ "$cleanup" -eq 1 ] && [ "$push" -eq 1 ] && rm -rf "$docs_dir"
exit 0
