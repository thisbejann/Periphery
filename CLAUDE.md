# CLAUDE.md

Periphery is a Windows tray app that configures the user's own mouse, keyboard and headset in place of each brand's own software.

## Workflow

Every feature follows this loop. Write no code for a feature before its tickets exist.

1. **Plan, in one thread:** `/grill-with-docs` → `/to-spec` → `/to-tickets`. `/grill-with-docs` grills against the docs and code and fills in `GLOSSARY.md` and `docs/adr/` as terms and decisions settle; plain `/grilling` is for questions that don't touch code. Tickets are GitHub issues with blocking links.
2. **Build, one thread per ticket:** `/ticket <n>` takes the issue to a green PR in its own worktree, with poteto-mode building it, then code review, PR, and watching checks. At most two tickets in flight, started in blocking order. `/ticket <n> --unattended` for scheduled overnight runs. An issue that already has a clear fix can skip step 1.
3. **Merge by hand:** the user reviews the PR and merges it, then `git pull` on `main` before the next ticket.

## Build (.NET)

- `dotnet build -c Release` and `dotnet test -c Release` pass with zero warnings. `Directory.Build.props` treats warnings as errors and enforces `.editorconfig` style in the build, so fix the cause rather than suppressing it.
- Suppress an analyzer rule only in `.editorconfig`, with a one-line comment that says why. Scope it to a folder glob when it applies to one area only.
- The SDK is pinned in `global.json`; CI (`.github/workflows/ci.yml`) reads the same file.
- CI also publishes `src/Periphery.Diag` trimmed, where trim warnings are errors too.

## Pull requests

- Each new function, integration, redirection, or bugfix that is meant to ship gets its own branch off `main` and its own PR. Open it without being asked.
- Do not open a PR for throwaway prototypes or requested artifacts (research notes, mockups, HTML previews, screenshots, one-off scripts). Put prototypes on a `prototype/<name>` branch, commit locally, and tell the user the branch name. Leave artifacts uncommitted unless the user asks for them in the repo.
- Changes to agent preferences (memory, reply style) go in memory, not a PR.
- Never mix unrelated commits in one PR. Check the branch before committing.
- After opening a PR, watch it until every check is green.
- A PR that changes anything visible (flyout, tray icon, menus) shows it in its description: screenshots or GIFs of the real app, with before/after when it changes existing UI. The user reviews from the PR without checking out the branch.
  - Capture with the `verify-periphery` skill.
  - The repo is public, so crop each image to Periphery's own UI. Leave out other windows, chat or agent transcripts, browser tabs, other tray icons, wallpaper, names and file paths. Check every frame of a GIF.
  - Commit the images to `pr-<number>/` on the orphan `pr-screenshots` branch (never to the feature branch).
  - Embed them with `https://github.com/thisbejann/Periphery/blob/pr-screenshots/pr-<number>/<file>?raw=true`.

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
