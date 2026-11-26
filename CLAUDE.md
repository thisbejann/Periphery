# CLAUDE.md

## Pull requests

- Each new function, integration, redirection, or bugfix that is meant to ship gets its own branch off `main` and its own PR. Open it without being asked.
- Do not open a PR for throwaway prototypes or requested artifacts (research notes, mockups, HTML previews, screenshots, one-off scripts). Put prototypes on a `prototype/<name>` branch, commit locally, and tell the user the branch name. Leave artifacts uncommitted unless the user asks for them in the repo.
- Changes to agent preferences (memory, reply style) go in memory, not a PR.
- Never mix unrelated commits in one PR. Check the branch before committing.
- After opening a PR, watch it until every check is green.
- A PR that changes anything visible (flyout, tray icon, menus) shows it in its description: screenshots or GIFs of the real app, with before/after when it changes existing UI. The user reviews from the PR without checking out the branch.
  - Capture with the `verify-periphery` skill.
  - Commit the images to `pr-<number>/` on the orphan `pr-screenshots` branch (never to the feature branch).
  - Embed them with `https://github.com/thisbejann/Periphery/blob/pr-screenshots/pr-<number>/<file>?raw=true`. The repo is private, so `raw.githubusercontent.com` links don't render.

## Rules and what enforces them

| Rule | Enforced by |
| --- | --- |
| No PRs from `proto/*` or `prototype/*` branches | `.claude/hooks/block-prototype-pr.mjs` (PreToolUse hook on `gh pr create`) |
| Shipping work never lands on `main` | `.claude/hooks/block-main-edits.mjs` (PreToolUse hook: Edit/Write to tracked files and `src/`, `tests/`, `tools/`, `.claude/`; `git commit` from the shell) |
| One worktree per ticket, two tickets at most | `/ticket` pre-flight (`.claude/skills/ticket`) |
| PRs are watched until checks are green | This file and `/ticket` |
| Prototypes go on `prototype/<name>` branches | This file only (judgment call) |
| No PRs for artifacts or preference changes | This file only (judgment call) |
| One concern per PR | This file only (judgment call) |
| UI PRs show real-app screenshots | This file only (judgment call) |

## Agent skills

### Issue tracker

Issues live in GitHub Issues for `thisbejann/Periphery`, managed with the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Triage labels

The five default triage labels: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one `GLOSSARY.md` and `docs/adr/` at the repo root, created as needed. See `docs/agents/domain.md`.
