# CLAUDE.md

## Pull requests

- Each new function, integration, redirection, or bugfix gets its own branch off `main` and its own PR. Open it without being asked.
- Never mix unrelated commits in one PR. Check the branch before committing.
- A PR that changes anything visible (flyout, tray icon, menus) shows it in its description: screenshots or GIFs of the real app, with before/after when it changes existing UI. The user reviews from the PR without checking out the branch.
  - Capture with the `verify-periphery` skill.
  - Commit the images to `pr-<number>/` on the orphan `pr-screenshots` branch (never to the feature branch).
  - Embed them with `https://github.com/thisbejann/Periphery/blob/pr-screenshots/pr-<number>/<file>?raw=true`. The repo is private, so `raw.githubusercontent.com` links don't render.
