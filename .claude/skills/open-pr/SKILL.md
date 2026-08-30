---
name: open-pr
description: Push the current branch and open a GitHub pull request with a short description, targeting the advance/* branch it was cut from, with any issues linked through the PR's Development panel instead of the body. Use when asked to open, raise or create a PR.
allowed-tools: Bash
---

# Open a pull request

One PR, a short body, issues linked as closing references rather than named in prose.

## Hard rules

1. **Never target `main`.** `main` only receives release merges, and any push to it publishes
   all 28 NuGet packages. The base is the `advance/*` branch the head was cut from — check
   `git log --oneline origin/advance/*..HEAD` or ask if it is ambiguous. `gh` auto-detects
   `main` as the base; that detection is wrong here, so always pass `--base` explicitly.
   The only PR into `main` is the release merge, which the `release` skill handles.
2. **No issue references in the body.** No `Fixes #172`, no `Closes #...`, no bare `#172`.
   Issues are attached through the Development panel (step 5).
3. **Keep the description short** — see below.
4. Never force-push or rewrite history, and never merge the PR.

## Workflow

1. **Locate the head.** `git branch --show-current`. If it is `main` or an `advance/*`
   branch, stop and ask which branch to open — do not guess.
2. **Push it.** `git push -u origin <branch>` if it has no upstream, otherwise `git push`.
   If a PR already exists for the branch, report it (`gh pr view --json url,number`) instead
   of trying to create a second one.
3. **See what the PR actually contains,** against the intended base:
   ```sh
   git log --oneline origin/<base>..HEAD
   git diff --stat origin/<base>..HEAD
   ```
   If that is more commits than the work you just did, say so in the report.
4. **Create it:**
   ```sh
   gh pr create --base <advance/x.y.z> --head <branch> --title "<title>" --body "$(cat <<'EOF'
   <two or three sentences, or up to four bullets>
   EOF
   )"
   ```
5. **Link the issues** the PR resolves, if any:
   ```sh
   sh .claude/skills/open-pr/scripts/link-issues.sh <pr-number> <issue-number>...
   ```
   The script attaches each issue as a closing reference through the
   `addCloseIssueReferences` GraphQL mutation — the same thing the Development sidebar does,
   so merging the PR closes the issues, and it prints the resulting list to confirm.
   To undo one, the mutation is `removeCloseIssueReferences` with the same arguments.
6. **Report** the PR URL, `base <- head`, the commit count, and which issues you linked.

## The description

Short. Someone reading the diff should not have to read a page first.

- Lead with one or two sentences saying what changed and why. Bullets only when the PR
  genuinely does several separable things, and then no more than four.
- No headings, no `## Summary` scaffolding, no checklists, no test plans, no restating the
  diff file by file — the Files tab already does that.
- No issue numbers or closing keywords (rule 2); the linked issues carry the context.
- Factual: describe the change, not its importance.
- Breaking changes are the exception worth spelling out — name the version that carries the
  break and what consumers must do.
