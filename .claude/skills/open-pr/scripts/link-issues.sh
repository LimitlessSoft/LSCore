#!/bin/sh
# Link issues to a pull request through GitHub's "Development" panel, so merging
# the PR closes them -- without any closing keyword in the PR description.
#
#   sh link-issues.sh <pr-number> <issue-number>...
#
# Run from inside the repository checkout. Requires the gh CLI, authenticated.
set -eu

if [ $# -lt 2 ]; then
    echo "usage: link-issues.sh <pr-number> <issue-number>..." >&2
    exit 2
fi

pr=$1
shift

pr_id=$(gh pr view "$pr" --json id --jq .id)

for issue in "$@"; do
    issue_id=$(gh issue view "$issue" --json id --jq .id)
    gh api graphql -f query='
        mutation($issue: ID!, $prs: [ID!]!) {
            addCloseIssueReferences(input: { issueId: $issue, pullRequestIds: $prs }) {
                clientMutationId
            }
        }' -f issue="$issue_id" -f prs="$pr_id" >/dev/null
    echo "linked #$issue -> PR #$pr"
done

repo=$(gh repo view --json nameWithOwner --jq .nameWithOwner)
owner=${repo%/*}
name=${repo#*/}

echo "Development panel of PR #$pr now closes:"
gh api graphql -f query='
    query($owner: String!, $name: String!, $pr: Int!) {
        repository(owner: $owner, name: $name) {
            pullRequest(number: $pr) {
                closingIssuesReferences(first: 20) { nodes { number title } }
            }
        }
    }' -f owner="$owner" -f name="$name" -F pr="$pr" \
    --jq '.data.repository.pullRequest.closingIssuesReferences.nodes[] | "  #\(.number) \(.title)"'
