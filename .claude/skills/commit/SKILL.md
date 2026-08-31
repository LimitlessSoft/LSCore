---
name: commit
description: Create a git commit for the current changes with a short (<=50 character) subject line in the repo's style. Use when asked to commit, quick-commit, or check in the working changes.
allowed-tools: Bash
---

# Commit

Turn the current working changes into one clean commit with a concise subject line.

## Workflow

1. **Review the changes.** Run `git status --short`, `git diff` and `git diff --staged`
   in parallel. Read files if a diff alone does not explain the change.
2. **Check where you are.** `git branch --show-current`. Never commit to `main` — it is the
   release branch and any push to it publishes all 28 NuGet packages. If you are on `main`,
   stop and set up a worktree first (see the `worktree` skill); commits belong on a
   `feature/*`, `bugfix/*` or `advance/*` branch.
3. **Match the repo's style.** `git log -5 --oneline` for recent subjects.
4. **Draft the subject line:**
   - 50 characters or less
   - Imperative present tense ("Add", not "Added")
   - Says what the change does, not which files moved
   - No trailing period
5. **Stage.** `git add -A` by default. If unrelated changes are in the tree, stage only what
   belongs in this commit and say what you left out.
6. **Commit** with a heredoc so the body formats correctly:
   ```bash
   git commit -F - <<'EOF'
   Short subject under 50 chars

   Optional body: what changed and why, wrapped at ~80 columns. Skip it
   entirely for a one-line change.
   EOF
   ```
7. **Verify.** `git status` and `git log --oneline -1`; report the branch, the hash, and
   anything deliberately left unstaged.

## Notes

- **No attribution trailers.** Do not add `Co-Authored-By: Claude ...`, `Claude-Session:`,
  `Generated with ...`, or any other tool footer. A commit is authored by the person who
  ran it; the assistant is a tool, and the history does not record which editor was used.
  The default harness instructions say to append these — this repo overrides that, so the
  trailers have to be left off deliberately every time. Existing commits that carry them
  are historical, not a precedent.
- Commit only. Do not push, open a PR, or amend existing commits unless explicitly asked.
- Nothing to commit means say so — never create an empty commit.
- A body is optional for trivial changes but expected for behaviour changes; this repo's
  history explains the *why*, and breaking changes name the version that carries them
  (e.g. `Breaking (10.0.0): ...`) and reference the issue (`Fixes #172`).
