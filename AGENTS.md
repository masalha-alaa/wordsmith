- Before starting any task, read [BEHAVIOR.md](BEHAVIOR.md) and check which past fixes and behavior decisions apply to the work.

- When a task resolves a bug or a general behavior change request that may apply to other modules or components, update [BEHAVIOR.md](BEHAVIOR.md) before finishing. Briefly state what triggered the problem and what should stay stable or work differently. Revise overlapping entries. Skip feature summaries, default values and implementation notes.

- Start each new task on a new branch from `develop`. If `develop` is behind `master`, pause and notify the user only when the branches differ in file content. Ignore merge-only differences when the files are identical.

- Commit and push your changes at the end of the task. Use a meaningful commit message with a bulleted list if you completed more than one item.

- When requested to merge into `develop` or `master`, always open a PR, even if not explicitly asked to. Report the PR with a link.

- The only time merging into `develop`/`master` without a PR is when explicitly asked to merge directly.

- Merging to other branches should be done with no PRs by default.

- Add appropriate prefixes to branches such as `fix/` `feature/` etc. 

- Do not create new branches while working on the same task, even if the task takes multiple user-assistant iterations.

- Always be consistent, and follow the existing app's theme, structure, wording, coding standards, prefer using existing modules and paths if applicable rather than re-inventing the wheel. At the end verify that the added features match the app's style.

- If asked to fix a certain bug, look for similar bugs across the app, and if found prompt the user whether they'd like to fix them.

- After fixing a bug explain what caused it.

- If asked a question, just answer the question; do not make changes unless requested.

- Do not edit CHANGELOG.md unless explicitly asked to.
